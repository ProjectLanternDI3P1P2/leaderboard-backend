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
DOCKER_LINE_LIMIT = 120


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
        validate_spec(package, spec)
    return data


def validate_spec(package, spec):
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
        validate_options(options)


def validate_options(options):
    for key, value in options.items():
        if (
            key not in {"Aliases", "PrivateAssets"}
            or not isinstance(value, str)
            or not re.fullmatch(r"\w+", value, flags=re.ASCII)
        ):
            raise ValueError("Invalid contract metadata")


def update_manifest(text, package, current, target):
    data = parse(text)
    spec = data["dependencies"][package]
    if spec["version"] != current:
        raise ValueError(f"Manifest disagrees with {package} {current}")
    spec["version"] = target
    return json.dumps(data, indent=2) + "\n"


def render_project(text, project, deps):
    # Only replace the managed block. Custom package metadata elsewhere is never stripped.
    first, marker, rest = text.partition("\n" + GROUP + "\n")
    if marker:
        _, end, suffix = rest.partition("  </ItemGroup>\n")
        if not end or GROUP in rest:
            raise ValueError("Ambiguous generated package group")
        text = first + suffix
    lines = []
    for package, spec in deps.items():
        if project in spec["projects"]:
            fields = {
                "Include": package,
                "Version": f"[{spec['version']}]",
                **spec["projects"][project],
            }
            attrs = [f'{key}="{value}"' for key, value in fields.items()]
            compact = "    <PackageReference " + " ".join(attrs) + " />"
            # CSharpier includes indentation in its 100-column limit. A longer PR
            # version can move the same reference across this boundary in either direction.
            if len(compact) > 100:
                lines.extend(
                    ["    <PackageReference", *("      " + attr for attr in attrs), "    />"]
                )
            else:
                lines.append(compact)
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
        pack = f"RUN dotnet pack {package}/{package}.csproj"
        options = "--configuration Release --output /local-packages"
        if not STABLE.fullmatch(version):
            options = f"-p:PackageVersion={version} {options}"
        separator = " "
        if len(pack) + len(options) + 1 > DOCKER_LINE_LIMIT:
            separator = " \\\n    "
        output += [
            f"COPY --from={name}-contracts {package} {package}",
            pack + separator + options,
        ]
    return prefix + "\n".join([*output, END]) + suffix


def context_line(package):
    name = package.split(".")[0].lower()
    return f"        {name}-contracts: ../{name}-backend\n"


def context_span(lines, service):
    # Parse only the fixed indentation of the service's build section. Never
    # interpret other YAML (Compose tags, variable substitutions or secrets).
    heading = f"  {service}:\n"
    if lines.count(heading) != 1:
        raise ValueError(f"Expected a single {service} Compose build")
    index = lines.index(heading) + 1
    while index < len(lines) and lines[index].startswith("    "):
        if lines[index] == "      additional_contexts:\n":
            return index + 1
        index += 1
    raise ValueError("Missing Compose build contexts")


def render_compose(text, data):
    lines = text.splitlines(keepends=True)
    start = end = context_span(lines, data["service"].lower())
    while end < len(lines) and lines[end].startswith("        "):
        if not re.fullmatch(r" {8}[a-z]+-contracts: \.\./[a-z]+-backend\n", lines[end]):
            raise ValueError("Unexpected entry in generated contexts")
        end += 1
    if start == end:
        raise ValueError("Expected existing Compose build contexts")
    lines[start:end] = [context_line(package) for package in data["dependencies"]]
    return "".join(lines)


def local_file(root, relative):
    file = root / relative
    if file.resolve() != file or not file.is_file():
        raise ValueError(f"Expected a regular checkout file: {relative}")
    return file


def generate(root, compose=None, write=False):
    root = root.resolve()
    data = parse(local_file(root, MANIFEST).read_text())
    deps = data["dependencies"]
    service = data["service"]
    if not (root / f"{service}.Presentation.slnx").is_file():
        raise ValueError("Manifest does not belong to this solution")
    projects = {
        p.parent.name.split(".")[-1]: local_file(root, p.relative_to(root))
        for p in root.glob(f"{service}.*/*.csproj")
    }
    required = {name for spec in deps.values() for name in spec["projects"]}
    if not required <= projects.keys():
        raise ValueError(f"Missing projects {required - projects.keys()}")
    edits = {path: render_project(path.read_text(), name, deps) for name, path in projects.items()}
    docker = local_file(root, "Dockerfile.dev")
    edits[docker] = render_docker(docker.read_text(), deps)
    if compose is not None:
        if compose.name != COMPOSE or compose.parent.resolve() not in {
            root,
            root.parent / "frontend-game",
        }:
            raise ValueError("Unexpected Compose destination")
        compose = local_file(compose.parent.resolve(), COMPOSE)
        edits[compose] = render_compose(compose.read_text(), data)
    changed = [p for p, updated in edits.items() if updated != p.read_text()]
    if changed and not write:
        raise ValueError(f"Regenerate from contracts.json with --write: {changed}")
    for path in changed:
        path.write_text(edits[path])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--compose",
        action="store_true",
        help="Optional sibling frontend-game/compose.backend.dev.yaml",
    )
    parser.add_argument(
        "--write", action="store_true", help="Apply generated changes instead of checking drift"
    )
    args = parser.parse_args()
    folder = Path.cwd()
    generate(
        folder, folder.parent / "frontend-game" / COMPOSE if args.compose else None, args.write
    )
