import Gio from 'gi://Gio';
import {fetchUsage} from '../gnome-extension/client.js';
const snapshot = await fetchUsage({}, new Gio.Cancellable());
if (snapshot.limits.length !== 2) throw new Error('Expected both Codex windows');
print('GJS live account read passed: two limits; no credentials or account details logged.');
