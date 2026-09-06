import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import {parseLimits} from './limits.mjs';

export class AuthError extends Error {}
export class RateLimitError extends Error {}

function executable(custom) {
    if (custom) {
        const path = custom.includes('/') ? custom : GLib.find_program_in_path(custom);
        if (path && GLib.file_test(path, GLib.FileTest.IS_EXECUTABLE)) return path;
        throw new Error('Codex executable not found. Check its path in Settings.');
    }
    const home = GLib.get_home_dir();
    const candidates = [GLib.find_program_in_path('codex'), home + '/.local/bin/codex',
        home + '/.npm-global/bin/codex', '/usr/local/bin/codex', '/usr/bin/codex'];
    // Desktop sessions don't normally inherit nvm's PATH.
    try {
        const root = Gio.File.new_for_path(home + '/.nvm/versions/node');
        const entries = root.enumerate_children('standard::name', Gio.FileQueryInfoFlags.NONE, null);
        try {
            let info;
            const versions = [];
            while ((info = entries.next_file(null))) versions.push(info.get_name());
            versions.sort((a, b) => b.localeCompare(a, undefined, {numeric: true}));
            for (const version of versions) candidates.push(root.get_path() + '/' + version + '/bin/codex');
        } finally { entries.close(null); }
    } catch (_) { /* nvm is optional */ }
    const found = candidates.find(p => p && GLib.file_test(p, GLib.FileTest.IS_EXECUTABLE));
    if (!found) throw new Error('Install Codex CLI and sign in with ChatGPT, or set its executable path in Settings.');
    return found;
}
function send(stream, message, cancel) {
    return new Promise((resolve, reject) => {
        stream.write_all_async(new TextEncoder().encode(JSON.stringify(message) + '\n'),
            GLib.PRIORITY_DEFAULT, cancel, (output, result) => {
                try { output.write_all_finish(result); resolve(); } catch (e) { reject(e); }
            });
    });
}
function readResult(stream, id, cancel) {
    return new Promise((resolve, reject) => {
        const read = () => stream.read_line_async(GLib.PRIORITY_DEFAULT, cancel, (input, result) => {
            try {
                const [line] = input.read_line_finish_utf8(result);
                if (line === null) throw new Error('Codex exited before replying. Check its installation.');
                if (!line.trim()) { read(); return; }
                const message = JSON.parse(line);
                if (message.id !== id) { read(); return; }
                if (message.error) {
                    const detail = message.error.message ?? '';
                    if (/429|too many requests/i.test(detail)) throw new RateLimitError('Rate limited by Codex.');
                    if (/401|unauthorized|not logged/i.test(detail)) throw new AuthError('Sign in again with codex login.');
                    throw new Error('Codex could not read account limits. Check your connection and retry.');
                }
                if (message.result === undefined) throw new Error('Unexpected Codex response.');
                resolve(message.result);
            } catch (e) { reject(e); }
        });
        read();
    });
}
export async function fetchUsage({command = '', home = '', timeoutSeconds = 20} = {}, cancel = new Gio.Cancellable()) {
    let process = null;
    let input = null;
    let output = null;
    let timedOut = false;
    let timer = GLib.timeout_add_seconds(GLib.PRIORITY_DEFAULT, timeoutSeconds, () => {
        timer = 0; timedOut = true; cancel.cancel(); return GLib.SOURCE_REMOVE;
    });
    try {
        const path = executable(command.trim());
        const launcher = new Gio.SubprocessLauncher({flags: Gio.SubprocessFlags.STDIN_PIPE |
            Gio.SubprocessFlags.STDOUT_PIPE | Gio.SubprocessFlags.STDERR_SILENCE});
        launcher.setenv('PATH', GLib.path_get_dirname(path) + ':' + (GLib.getenv('PATH') ?? '/usr/bin:/bin'), true);
        if (home.trim()) launcher.setenv('CODEX_HOME', home.trim(), true);
        process = launcher.spawnv([path, 'app-server']);
        input = new Gio.DataInputStream({base_stream: process.get_stdout_pipe()});
        output = process.get_stdin_pipe();
        await send(output, {id: 0, method: 'initialize', params: {
            clientInfo: {name: 'codex_tray', title: 'codex-tray', version: 'gnome'}}}, cancel);
        await readResult(input, 0, cancel);
        await send(output, {method: 'initialized', params: {}}, cancel);
        await send(output, {id: 1, method: 'account/read', params: {refreshToken: false}}, cancel);
        const account = (await readResult(input, 1, cancel)).account;
        if (account?.type !== 'chatgpt') throw new AuthError('Run codex login and sign in with ChatGPT, then Refresh now. API keys do not provide subscription limits.');
        await send(output, {id: 2, method: 'account/rateLimits/read'}, cancel);
        const result = await readResult(input, 2, cancel);
        return {limits: parseLimits(result), fetchedAt: new Date()};
    } catch (e) {
        if (timedOut) throw new Error('Codex timed out after ' + timeoutSeconds + ' seconds.');
        throw e;
    } finally {
        if (timer) GLib.source_remove(timer);
        // Close the pipes explicitly so an npm wrapper's child also observes EOF.
        for (const stream of [output, input]) {
            if (!stream) continue;
            await new Promise(resolve => stream.close_async(GLib.PRIORITY_DEFAULT, null, (s, result) => {
                try { s.close_finish(result); } catch (_) { }
                resolve();
            }));
        }
        try { process?.force_exit(); } catch (_) { }
        process?.wait_async(null, (proc, result) => { try { proc.wait_finish(result); } catch (_) { } });
    }
}
