import GObject from 'gi://GObject';
import GLib from 'gi://GLib';
import Gio from 'gi://Gio';
import St from 'gi://St';
import Clutter from 'gi://Clutter';
import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';
import * as PanelMenu from 'resource:///org/gnome/shell/ui/panelMenu.js';
import * as PopupMenu from 'resource:///org/gnome/shell/ui/popupMenu.js';
import {fetchUsage, AuthError, RateLimitError} from './client.js';
import {pickLimit, alertEvents} from './limits.mjs';

function resetText(seconds) {
    if (!seconds) return '';
    return new Date(seconds * 1000).toLocaleString(undefined, {weekday: 'short', hour: '2-digit', minute: '2-digit'});
}
const Indicator = GObject.registerClass({GTypeName: 'CodexTrayIndicator'}, class Indicator extends PanelMenu.Button {
    _init(extension) {
        super._init(0.5, 'Codex usage');
        this._ext = extension;
        this._settings = extension.getSettings();
        this._snapshot = null;
        this._status = 'Reading Codex limits…';
        this._alerts = new Map();
        this._dead = false;
        this._busy = false;
        this._generation = 0;
        this._retryAt = 0;
        this._backoff = 0;
        this._icons = {};
        for (const name of ['green', 'orange', 'red', 'gray', 'white'])
            this._icons[name] = Gio.icon_new_for_string(extension.path + '/icons/terminal-' + name + '.svg');
        const box = new St.BoxLayout();
        this._icon = new St.Icon({gicon: this._icons.gray, icon_size: 18});
        this._label = new St.Label({text: '', y_align: Clutter.ActorAlign.CENTER, style_class: 'cx-panel-label'});
        box.add_child(this._icon); box.add_child(this._label); this.add_child(box);
        const title = new PopupMenu.PopupBaseMenuItem({reactive: false, can_focus: false});
        title.add_child(new St.Label({text: 'Codex usage', style_class: 'cx-section-title'}));
        this.menu.addMenuItem(title);
        this._bars = new PopupMenu.PopupBaseMenuItem({reactive: false, can_focus: false});
        this._barsBox = new St.BoxLayout({style_class: 'cx-bars'});
        this._bars.add_child(this._barsBox); this.menu.addMenuItem(this._bars);
        const status = new PopupMenu.PopupBaseMenuItem({reactive: false, can_focus: false});
        this._statusLabel = new St.Label({text: '', style_class: 'cx-status'});
        this._statusLabel.clutter_text.line_wrap = true;
        status.add_child(this._statusLabel); this.menu.addMenuItem(status);
        this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());
        this.menu.addAction('Refresh now', () => this._poll());
        this.menu.addAction('Sign-in help', () => Main.notify('Connect Codex',
            'In a terminal, run codex login and sign in with ChatGPT. Then choose Refresh now. Custom executable and Codex home paths are in Settings.'));
        this.menu.addAction('Settings…', () => extension.openPreferences());
        this.menu.connect('open-state-changed', (_menu, open) => { if (open) this._render(); });
        this._changed = this._settings.connect('changed', (_s, key) => {
            if (key === 'poll-interval-seconds') this._schedule();
            if (['codex-command', 'codex-home'].includes(key)) {
                this._generation++;
                this._cancel?.cancel();
                this._snapshot = null; this._alerts.clear(); this._retryAt = this._backoff = 0;
                this._status = 'Account settings changed…';
                if (!this._busy) this._poll();
            }
            this._render();
        });
        this._render(); this._schedule(); this._poll();
    }
    _schedule() {
        if (this._timer) GLib.source_remove(this._timer);
        this._timer = GLib.timeout_add_seconds(GLib.PRIORITY_DEFAULT,
            this._settings.get_int('poll-interval-seconds'), () => { this._poll(); return GLib.SOURCE_CONTINUE; });
    }
    async _poll() {
        if (this._dead || this._busy || Date.now() < this._retryAt) return;
        this._busy = true;
        const generation = this._generation;
        const cancel = new Gio.Cancellable(); this._cancel = cancel;
        try {
            const snapshot = await fetchUsage({command: this._settings.get_string('codex-command'),
                home: this._settings.get_string('codex-home')}, cancel);
            if (this._dead || generation !== this._generation) return;
            this._snapshot = snapshot;
            this._retryAt = this._backoff = 0;
            this._status = snapshot.limits.length ? '' : 'No Codex limit windows available for this account.';
            const events = alertEvents(this._alerts, snapshot.limits, {
                threshold: this._settings.get_int('alert-threshold'),
                muted: this._settings.get_boolean('mute-all'),
                notifyThreshold: this._settings.get_boolean('notify-threshold'),
                exceeded: this._settings.get_boolean('notify-exceeded'),
                reset: this._settings.get_boolean('notify-reset')});
            for (const {limit, type} of events) Main.notify('Codex: ' + limit.label +
                (type === 'reset' ? ' limit reset' : type === 'exceeded' ? ' limit reached' : ' nearing limit'),
                Math.round(limit.percent) + '% used.' + (limit.resetsAt ? ' Resets ' + resetText(limit.resetsAt) + '.' : ''));
        } catch (e) {
            if (this._dead || generation !== this._generation) return;
            if (e instanceof AuthError) { this._snapshot = null; this._alerts.clear(); }
            if (e instanceof RateLimitError) {
                this._backoff = Math.min(1800, this._backoff ? this._backoff * 2 : 60);
                this._retryAt = Date.now() + this._backoff * 1000;
            }
            this._status = (this._snapshot ? 'Stale · ' + this._snapshot.fetchedAt.toLocaleTimeString() + '\n' : '') +
                e.message + (this._retryAt > Date.now() ? ' Retrying after ' + new Date(this._retryAt).toLocaleTimeString() : '');
        } finally {
            this._busy = false;
            if (this._cancel === cancel) this._cancel = null;
            if (!this._dead) {
                this._render();
                if (generation !== this._generation) this._poll();
            }
        }
    }
    _classify(percent) {
        if (percent === null) return 'stale';
        if (percent >= this._settings.get_int('alert-threshold')) return 'critical';
        if (percent >= this._settings.get_int('high-threshold')) return 'high';
        if (percent >= 60) return 'warn';
        return 'ok';
    }
    _render() {
        const limits = this._snapshot?.limits ?? [];
        const picked = pickLimit(limits, this._settings.get_string('percent-bucket'));
        const state = this._classify(picked?.percent ?? null);
        const colour = {stale: 'gray', critical: 'red', high: 'orange', warn: 'green', ok: 'green'}[state];
        this._icon.gicon = this._icons[this._settings.get_boolean('monochrome-icon') ? 'white' : colour];
        this._label.text = picked && this._settings.get_boolean('show-percent-label') ? Math.round(picked.percent) + '%' : '';
        this._label.style_class = 'cx-panel-label cx-text-' + state;
        this._label.visible = this._label.text !== '';
        this._barsBox.destroy_all_children();
        this._bars.visible = limits.length > 0;
        for (const limit of limits) {
            const cls = this._classify(limit.percent);
            const column = new St.BoxLayout({vertical: true, style_class: 'cx-bar-column'});
            const track = new St.Widget({width: 22, height: 80, style_class: 'cx-bar-track'});
            const h = limit.percent === null ? 0 : Math.max(3, Math.round(80 * limit.percent / 100));
            const fill = new St.Widget({width: 22, height: h, style_class: 'cx-bar-fill cx-fill-' + cls});
            fill.set_position(0, 80 - h); track.add_child(fill);
            column.add_child(new St.Bin({child: track, x_align: Clutter.ActorAlign.CENTER}));
            column.add_child(new St.Label({text: limit.percent === null ? '–' : Math.round(limit.percent) + '%',
                style_class: 'cx-bar-percent cx-text-' + cls}));
            column.add_child(new St.Label({text: limit.label, style_class: 'cx-bar-name'}));
            column.add_child(new St.Label({text: limit.resetsAt ? '↺ ' + resetText(limit.resetsAt) : '', style_class: 'cx-bar-reset'}));
            this._barsBox.add_child(column);
        }
        this._statusLabel.text = this._status;
        this._statusLabel.visible = !!this._status;
    }
    destroy() {
        this._dead = true;
        this._cancel?.cancel();
        if (this._timer) GLib.source_remove(this._timer);
        this._settings.disconnect(this._changed);
        super.destroy();
    }
});
export default class CodexTrayExtension extends Extension {
    enable() { this._indicator = new Indicator(this); Main.panel.addToStatusArea(this.uuid, this._indicator); }
    disable() { this._indicator?.destroy(); this._indicator = null; }
}
