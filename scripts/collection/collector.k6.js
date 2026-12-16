import { check } from 'k6';
import exec from 'k6/execution';
import http from 'k6/http';
import { Counter } from 'k6/metrics';

const base = __ENV.CAPACITY_URL;
const seconds = Number(__ENV.CAPACITY_SECONDS);
const summary = __ENV.CAPACITY_SUMMARY;
const rate = 50;
const expected = seconds * rate;
if (!/^http:\/\/127\.0\.0\.1:\d+$/.test(base) || ![5, 600].includes(seconds) || !summary) {
    throw new Error('Expected a loopback CAPACITY_URL, CAPACITY_SECONDS of 5 or 600 and a CAPACITY_SUMMARY file.');
}

const requests = new Counter('publish_requests');
const confirmed = new Counter('publish_confirmed');

export const options = {
    scenarios: {
        collector: {
            executor: 'constant-arrival-rate',
            rate,
            timeUnit: '1s',
            duration: seconds + 's',
            preAllocatedVUs: 20,
            gracefulStop: '10s',
        },
    },
    discardResponseBodies: true,
    maxRedirects: 0,
    systemTags: ['status', 'method', 'name', 'scenario', 'expected_response'],
    thresholds: {
        checks: ['rate==1'],
        http_req_failed: ['rate==0'],
        dropped_iterations: ['count==0'],
        publish_requests: ['count==' + expected],
        publish_confirmed: ['count==' + expected],
    },
};

export default function publishEvent() {
    const index = exec.scenario.iterationInTest;
    // A timer tick on the exclusive end boundary must not generate a surplus event.
    if (index >= expected) return;
    const scheduledMs = exec.scenario.startTime + index * (1000 / rate);
    requests.add(1);
    const response = http.post(base + '/publish/' + index + '?scheduledMs=' + scheduledMs, null, {
        tags: { name: 'POST /publish/:index' },
        timeout: '10s',
    });
    const ok = check(response, { 'broker confirmed': r => r.status === 204 });
    confirmed.add(ok ? 1 : 0);
}

export function handleSummary(data) {
    const count = key => data.metrics[key]?.values.count ?? 0;
    const result = {
        Requests: count('publish_requests'),
        Confirmed: count('publish_confirmed'),
        Dropped: count('dropped_iterations'),
        DurationMs: data.state.testRunDurationMs,
    };
    return { [summary]: JSON.stringify(result) };
}
