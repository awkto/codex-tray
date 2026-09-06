import assert from 'node:assert/strict';
import {parseLimits, pickLimit, alertEvents} from '../gnome-extension/limits.mjs';
const limits = parseLimits({rateLimitsByLimitId: {
    codex: {primary: {usedPercent: 10, windowDurationMins: 300, resetsAt: 1800000000},
        secondary: {usedPercent: 91, windowDurationMins: 10080, resetsAt: 1800500000}},
    other: {primary: {usedPercent: 100}}}});
assert.equal(limits.length, 2);
assert.equal(pickLimit(limits, 'weekly').percent, 91);
assert.equal(pickLimit(limits, 'worst').key, 'weekly');
assert.equal(parseLimits({rateLimits: {limitId: 'other', primary: {usedPercent: 1}}}).length, 0);
assert.equal(parseLimits({rateLimits: null}).length, 0);
assert.equal(parseLimits({rateLimits: {primary: {usedPercent: null}}})[0].percent, null);
assert.equal(pickLimit([{key: 'session', percent: null}], 'worst'), null);
assert.equal(parseLimits({rateLimits: {primary: {usedPercent: 101, windowDurationMins: 10080},
    secondary: {usedPercent: 30, windowDurationMins: 300}}})[0].key, 'session');
const options = {threshold: 90, notifyThreshold: true, exceeded: true, reset: true, muted: false};
const state = new Map();
assert.equal(alertEvents(state, limits, options)[0].type, 'threshold');
assert.equal(alertEvents(state, limits, options).length, 0);
assert.equal(alertEvents(state, [{...limits[1], percent: 100}], options)[0].type, 'exceeded');
assert.equal(alertEvents(state, [{...limits[1], percent: 0, resetsAt: 1800600000}], options)[0].type, 'reset');
assert.equal(alertEvents(new Map(), limits, {...options, muted: true}).length, 0);
console.log('GNOME parsing, selected limits, notification edges, reset and mute tests passed.');
