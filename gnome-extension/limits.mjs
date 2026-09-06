// Pure quota and alert logic, shared by the extension and headless tests.
export function parseLimits(result) {
    const bucket = result.rateLimitsByLimitId?.codex ?? result.rateLimits;
    if (!bucket || (bucket.limitId && bucket.limitId !== 'codex')) return [];
    const limits = new Map();
    for (const [field, fallback] of [['primary', 'session'], ['secondary', 'weekly']]) {
        const window = bucket[field];
        if (!window) continue;
        const key = window.windowDurationMins === 300 ? 'session'
            : window.windowDurationMins === 10080 ? 'weekly' : fallback;
        limits.set(key, {key, label: key === 'session' ? '5-hour' : 'Weekly',
            percent: typeof window.usedPercent === 'number' && Number.isFinite(window.usedPercent)
                ? Math.max(0, Math.min(100, window.usedPercent)) : null,
            resetsAt: Number.isFinite(window.resetsAt) && window.resetsAt > 0 && window.resetsAt <= 253402300799
                ? window.resetsAt : null});
    }
    return [...limits.values()].sort((a, b) => a.key === b.key ? 0 : a.key === 'session' ? -1 : 1);
}
export function pickLimit(limits, key) {
    const known = limits.filter(l => l.percent !== null);
    return known.find(l => l.key === key) ?? known.reduce((a, b) => !a || b.percent > a.percent ? b : a, null);
}
export function alertEvents(state, limits, options) {
    const events = [];
    for (const limit of limits) {
        if (limit.percent === null) continue;
        const previous = state.get(limit.key) ?? {};
        const newWindow = previous.reset && limit.resetsAt > previous.reset;
        if (newWindow) {
            if (previous.threshold && options.reset && !options.muted) events.push({limit, type: 'reset'});
            previous.threshold = previous.exceeded = false;
        }
        previous.reset = limit.resetsAt ?? previous.reset;
        if (limit.percent < options.threshold - 5) previous.threshold = false;
        if (limit.percent < 95) previous.exceeded = false;
        if (!options.muted) {
            if (limit.percent >= 100 && !previous.exceeded && options.exceeded) {
                events.push({limit, type: 'exceeded'});
                previous.exceeded = previous.threshold = true;
            } else if (limit.percent >= options.threshold && !previous.threshold && options.notifyThreshold) {
                events.push({limit, type: 'threshold'}); previous.threshold = true;
            }
        }
        state.set(limit.key, previous);
    }
    return events;
}
