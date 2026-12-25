"""Generate .NET references and local packaging from each consumer's contracts.json."""

import argparse
import json
import re
from pathlib import Path
from xml.etree import ElementTree

from contract_versions import MANUAL, PR, PRODUCERS, STABLE

MANIFEST = "contracts.json"
COMPOSE = "compose.backend.dev.yaml"
START = "# BEGIN generated contracts"
END = "# END generated contracts"
GROUP = '  <ItemGroup Label="LanternContracts">'


def parse(text):
    def unique(items):
        if len(dict(items)) != len(items):
            raise ValueError("Duplicate contract declaration")
        return dict(items)

    data = json.loads(text, object_pairs_hook=unique)
    if (
        not isinstance(data, dict)
        or set(data) != {"service", "dependencies"}
        or f"{data['service']}.Contracts" not in PRODUCERS
    ):
        raise ValueError("Expected service and dependencies")
    deps = data["dependencies"]
    if not isinstance(deps, dict) or not deps:
        raise ValueError("Expected a dependency map")
    for package, spec in deps.items():
        if package not in PRODUCERS or package == data["service"] + ".Contracts":
            raise ValueError(f"Unknown or circular dependency {package}")
        if (
            not isinstance(spec, dict)
            or set(spec) != {"version", "projects"}
            or not isinstance(spec["version"], str)
            or not any(pattern.fullmatch(spec["version"]) for pattern in (STABLE, MANUAL, PR))
        ):
            raise ValueError(f"Invalid declaration for {package}")
        if not isinstance(spec["projects"], dict) or not spec["projects"]:
            raise ValueError(f"Missing projects for {package}")
        for project, options in spec["projects"].items():
            if not re.fullmatch(r"[A-Za-z0-9]+", project) or not isinstance(options, dict):
                raise ValueError("Invalid project")
            for key, value in options.items():
                if (
                    key not in {"Aliases", "PrivateAssets"}
                    or not isinstance(value, str)
                    or not re.fullmatch(r"[A-Za-z0-9_]+", value)
                ):
                    raise ValueError("Invalid contract metadata")
    return data


def update_manifest(text, package, current, target):
    data = parse(text)
    spec = data["dependencies"][package]
    if spec["version"] != current:
        raise ValueError(f"Manifest disagrees with {package} {current}")
    spec["version"] = target
    return json.dumps(data, indent=2) + "\n"


def render_project(text, project, deps):
    # Only replace the managed block. Custom package metadata elsewhere is never stripped.
    text = re.sub(r"\n" + re.escape(GROUP) + r"\n.*?  </ItemGroup>\n", "", text, flags=re.DOTALL)
    lines = []
    for package, spec in deps.items():
        if project in spec["projects"]:
            fields = {
                "Include": package,
                "Version": f"[{spec['version']}]",
                **spec["projects"][project],
            }
            attrs = [f'{key}="{value}"' for key, value in fields.items()]
            if len(attrs) > 3:
                lines.extend(
                    ["    <PackageReference", *("      " + attr for attr in attrs), "    />"]
                )
            else:
                lines.append("    <PackageReference " + " ".join(attrs) + " />")
    if lines:
        block = "\n".join([GROUP, *lines, "  </ItemGroup>"])
        text = text.replace("</Project>", f"\n{block}\n</Project>")
    refs = [
        ref.get("Include")
        for ref in ElementTree.fromstring(text).iter("PackageReference")
        if ref.get("Include") in PRODUCERS
    ]
    if sorted(refs) != sorted(pkg for pkg, s in deps.items() if project in s["projects"]):
        raise ValueError(f"Unmanaged references in {project}")
    return text


def render_docker(text, deps):
    if text.count(START) != 1 or text.count(END) != 1:
        raise ValueError("Missing or repeated Dockerfile.dev generation markers")
    prefix, _, body = text.partition(START)
    _, marker, suffix = body.partition(END)
    if not marker:
        raise ValueError("Reversed Dockerfile.dev markers")
    output = [START]
    for package, spec in deps.items():
        name = package.split(".")[0].lower()
        version = spec["version"]
        flag = "" if STABLE.fullmatch(version) else f" -p:PackageVersion={version}"
        output += [
            f"COPY --from={name}-contracts {package} {package}",
            f"RUN dotnet pack {package}/{package}.csproj{flag} --configuration Release --output /local-packages",
        ]
    return prefix + "\n".join([*output, END]) + suffix


def render_compose(text, data):
    service = data["service"].lower()
    section = rf"(?ms)(^  {service}:\n(?:(?:    [^\n]*\n))*?      additional_contexts:\n)((?:        [a-z]+-contracts: \.\./[a-z]+-backend\n)+)"
    contexts = ""
    for package in data["dependencies"]:
        name = package.split(".")[0].lower()
        contexts += f"        {name}-contracts: ../{name}-backend\n"
    # Refuse to rewrite a partial list if custom contexts or comments interrupt it.
    result, count = re.subn(section + r"(?!        )", lambda m: m[1] + contexts, text)
    if count != 1:
        raise ValueError(f"Expected a single {service} Compose build")
    return result


def generate(root, compose=None, write=False):
    data = parse((root / MANIFEST).read_text())
    deps = data["dependencies"]
    service = data["service"]
    if not (root / f"{service}.Presentation.slnx").is_file():
        raise ValueError("Manifest does not belong to this solution")
    projects = {p.parent.name.split(".")[-1]: p for p in root.glob(f"{service}.*/*.csproj")}
    required = {name for spec in deps.values() for name in spec["projects"]}
    if not required <= projects.keys():
        raise ValueError(f"Missing projects {required - projects.keys()}")
    edits = {path: render_project(path.read_text(), name, deps) for name, path in projects.items()}
    docker = root / "Dockerfile.dev"
    edits[docker] = render_docker(docker.read_text(), deps)
    if compose is not None:
        edits[compose] = render_compose(compose.read_text(), data)
    changed = [p for p, updated in edits.items() if updated != p.read_text()]
    if changed and not write:
        raise ValueError(f"Regenerate from contracts.json with --write: {changed}")
    for path in changed:
        path.write_text(edits[path])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path.cwd())
    parser.add_argument(
        "--compose", type=Path, help="Optional sibling frontend-game/compose.backend.dev.yaml"
    )
    parser.add_argument(
        "--write", action="store_true", help="Apply generated changes instead of checking drift"
    )
    args = parser.parse_args()
    generate(args.root, args.compose, args.write)
