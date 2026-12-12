// The Windows app's smoke run, on a Windows runner (.github/workflows/windows.yml): the app started with folders of
// its own and its debug bridge (CRATEDIG_DEBUG_PORT), this checks it from outside.
//
//   node smoke.mjs check     waits for the server; sees the first run's setup, each of its screens and Settings' tabs
//                            drawn, and leaves the setup; then reads the page over WebView2's DevTools Protocol:
//                            loaded, logged in, and told it is in the Windows app and what that app offers; then asks
//                            the app where it stands with Windows (identity, notifications, keeping awake), then the
//                            router port (no router on a runner: "did not answer") and the firewall read
//   node smoke.mjs restart   kills the server, then waits for the app to start it again, in its job, and show the page
//   node smoke.mjs running   waits for the server only (after the app is started again)
//   node smoke.mjs quit      Quit through the debug bridge, then waits for the server's process to end
//   node smoke.mjs tempo     for an app that carries the tempo helper: the server logged the helper's version line
//                            (CRATEDIG_SMOKE_HELPER_VERSION, the app's rbx\VERSION) at start; then a click track at
//                            128 BPM in the downloads folder (SLSKD_DOWNLOADS_DIR), recorded as a finished download in
//                            the server's transfers database, is analysed through the page's own login, and its BPM
//                            reads 128. Needs the window open, as after check
//
// The server's process id is kept in smoke-server.pid in the app's folder, for the next mode and the workflow.
//
// Reads CRATEDIG_SMOKE_HOME (the app's folder: desktop.json, debug-token), CRATEDIG_DEBUG_PORT and
// CRATEDIG_DEVTOOLS_PORT. Needs Node 22 or later (fetch and WebSocket built in; node:sqlite from 22.13 for tempo).
// Prints no secret.

import { randomUUID } from 'node:crypto';
import { readdir, readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';

const home = process.env.CRATEDIG_SMOKE_HOME;
const bridgePort = Number(process.env.CRATEDIG_DEBUG_PORT);
const devToolsPort = Number(process.env.CRATEDIG_DEVTOOLS_PORT || bridgePort + 1);
const mode = process.argv[2];

if (!home || !bridgePort || !['check', 'restart', 'running', 'quit', 'tempo'].includes(mode)) {
  console.error('usage: CRATEDIG_SMOKE_HOME=... CRATEDIG_DEBUG_PORT=... node smoke.mjs check|restart|running|quit|tempo');
  process.exit(2);
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

// polls `attempt` until it returns something, for up to `seconds`
const until = async (what, seconds, attempt) => {
  const deadline = Date.now() + seconds * 1000;
  let last;
  while (Date.now() < deadline) {
    try {
      const value = await attempt();
      if (value) {
        console.log(`ok: ${what}`);
        return value;
      }
    } catch (error) {
      last = error;
    }

    await sleep(1000);
  }

  throw new Error(`timed out waiting for ${what}${last ? `: ${last.message}` : ''}`);
};

const settings = await until('desktop.json', 60, async () =>
  JSON.parse(await readFile(join(home, 'desktop.json'), 'utf8')),
);
const token = (
  await until('the debug token', 60, () => readFile(join(home, 'debug-token'), 'utf8'))
).trim();

const bridge = async (method, path, body) => {
  const response = await fetch(`http://127.0.0.1:${bridgePort}${path}`, {
    body,
    headers: { Authorization: `Bearer ${token}` },
    method,
  });
  if (!response.ok) throw new Error(`${method} ${path}: ${response.status} ${await response.text()}`);
  return response.json();
};

const alive = (pid) => {
  try {
    process.kill(pid, 0);
    return true;
  } catch {
    return false;
  }
};

const assert = (condition, what) => {
  if (!condition) throw new Error(`failed: ${what}`);
  console.log(`ok: ${what}`);
};

const pidFile = join(home, 'smoke-server.pid');

// the page, as WebView2 shows it: over its DevTools Protocol, on loopback. Gives a function that evaluates an
// expression in the page (awaiting a promise) and returns its value, and one that closes the socket
const openPage = async () => {
  const ui = `http://127.0.0.1:${settings.port}/`;
  const target = await until('the page in WebView2', 120, async () => {
    const list = await (await fetch(`http://127.0.0.1:${devToolsPort}/json/list`)).json();
    return list.find((t) => t.type === 'page' && t.url.startsWith(ui));
  });

  const socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => {
    socket.onopen = resolve;
    socket.onerror = () => reject(new Error('the DevTools socket did not open'));
  });

  let next = 0;
  const waiting = new Map();
  socket.onmessage = (event) => {
    const message = JSON.parse(event.data);
    waiting.get(message.id)?.(message);
    waiting.delete(message.id);
  };
  const send = (method, params) =>
    new Promise((resolve) => {
      next += 1;
      waiting.set(next, resolve);
      socket.send(JSON.stringify({ id: next, method, params }));
    });

  const evaluate = async (expression) => {
    const answer = await send('Runtime.evaluate', { awaitPromise: true, expression, returnByValue: true });
    return answer.result?.result?.value;
  };

  return { close: () => socket.close(), evaluate, url: target.url };
};

// a click track as the server's tests write one (TempoToolTests.WriteClickTrack): 16-bit stereo WAV at 44.1 kHz, a
// short low thump on every beat
const clickTrack = (bpm, seconds) => {
  const rate = 44100;
  const total = seconds * rate;
  const samples = new Float64Array(total);
  const thump = Math.trunc(0.08 * rate);
  for (let beat = 0; bpm > 0; beat++) {
    const start = Math.round((beat * 60.0) / bpm * rate);
    if (start >= total) break;
    for (let i = 0; i < Math.min(thump, total - start); i++) {
      const t = i / rate;
      samples[start + i] += 0.9 * Math.exp(-t * 45.0) * Math.sin(2 * Math.PI * 60.0 * t);
    }
  }

  const data = total * 2 * 2;
  const wav = Buffer.alloc(44 + data);
  wav.write('RIFF', 0, 'ascii');
  wav.writeInt32LE(36 + data, 4);
  wav.write('WAVEfmt ', 8, 'ascii');
  wav.writeInt32LE(16, 16);
  wav.writeInt16LE(1, 20);
  wav.writeInt16LE(2, 22);
  wav.writeInt32LE(rate, 24);
  wav.writeInt32LE(rate * 4, 28);
  wav.writeInt16LE(4, 32);
  wav.writeInt16LE(16, 34);
  wav.write('data', 36, 'ascii');
  wav.writeInt32LE(data, 40);
  samples.forEach((sample, i) => {
    const value = Math.max(-32768, Math.min(32767, Math.trunc(sample * 32767)));
    wav.writeInt16LE(value, 44 + i * 4);
    wav.writeInt16LE(value, 44 + i * 4 + 2);
  });
  return wav;
};

// the server running, in the app's job; `other` is a process id it must no longer have
const running = async (what, seconds, other) => {
  const server = await until(what, seconds, async () => {
    const state = await bridge('GET', '/server');
    if (state.state === 'failed') throw new Error(`the server failed: ${state.failure}`);
    return state.state === 'running' && state.pid && state.pid !== other ? state : null;
  });
  assert(server.inJob === true, "the server is in the app's job");
  assert(alive(server.pid), `the server's process ${server.pid} runs`);
  await writeFile(pidFile, String(server.pid));
  return server;
};

if (mode === 'running') {
  await running('the server running', 240);
} else if (mode === 'restart') {
  const before = await running('the server running', 30);
  process.kill(before.pid);
  await until(`the server's process ${before.pid} ended`, 10, () => !alive(before.pid));
  await running('the server started again after it was killed', 120, before.pid);
  await until('the page shown again', 120, async () => (await bridge('GET', '/window')).page);
} else if (mode === 'check') {
  const refused = await fetch(`http://127.0.0.1:${bridgePort}/server`);
  assert(refused.status === 401, 'the debug bridge refuses a request without its token');

  await running('the server running', 240);

  // the first run: the setup, in place of the page. Each of its screens is drawn, then Not Now leaves it
  const setup = await until('the setup on the first run', 60, async () => {
    const state = await bridge('GET', '/setup');
    return state.shown ? state : null;
  });
  assert(setup.step === 'choose', 'the setup starts at Welcome');
  for (const [screen, step] of [
    ['signin', 'account'],
    ['create', 'account'],
    ['sharing', 'sharing'],
    ['choose', 'choose'],
  ]) {
    const shown = await bridge('POST', '/setup', `show ${screen}`);
    assert(shown.shown && shown.step === step, `the setup draws ${screen}`);
  }
  assert((await bridge('GET', '/window')).page === false, 'no page while the setup is on screen');

  // Settings, on each tab; opening it is a way out of the setup, as Not Now is
  const tabs = ['General', 'Account', 'Sharing', 'Downloads', 'Conversion', 'Network'];
  for (const tab of tabs) {
    const opened = await bridge('POST', '/settings', tab.toLowerCase());
    assert(opened.open && opened.tab === tab, `Settings opens on ${tab}`);
    assert(JSON.stringify(opened.tabs) === JSON.stringify(tabs), 'Settings has its six tabs');
    assert(opened.changed === false, 'nothing reads as changed before anything is');
  }
  assert((await bridge('POST', '/settings', 'close')).open === false, 'Settings closes');
  assert((await bridge('GET', '/setup')).shown === false, 'Settings left the setup');

  // the setup again, and out of it with Not Now
  assert((await bridge('POST', '/setup', 'show choose')).shown, 'the setup can be shown again');
  assert((await bridge('POST', '/setup', 'notnow')).shown === false, 'Not Now leaves the setup');

  const view = await openPage();
  const page = await until('the page logged in', 120, async () => {
    const value = await view.evaluate(`(async () => {
        const token = sessionStorage.getItem('slskd-token');
        const session = token
          ? (await fetch('/api/v0/session', { headers: { Authorization: 'Bearer ' + token } })).status
          : 0;
        return {
          channel: typeof window.chrome?.webview?.postMessage === 'function',
          offers: window.cratedigShell?.offers ?? null,
          platform: window.cratedigShell?.platform ?? null,
          rendered: (document.getElementById('root')?.childElementCount ?? 0) > 0,
          session,
          token: Boolean(token),
        };
      })()`);
    return value?.session === 200 && value.rendered ? value : null;
  });
  view.close();

  console.log(JSON.stringify({ ...page, url: view.url }, null, 2));
  assert(page.platform === 'windows', "window.cratedigShell.platform is 'windows'");
  assert(page.channel, 'the page has the WebView2 channel');
  assert(page.token, 'the login was in session storage before the page ran');
  for (const offer of ['sections', 'showInFinder', 'logOut', 'restartServer', 'dropFiles', 'openSettings']) {
    assert(page.offers?.includes(offer), `the shell offers ${offer}`);
  }

  // desktop integration (docs/plans/windows-app.md, W7): what the page may ask of it
  for (const offer of ['dragFile', 'chooseFiles', 'chooseFolder', 'conversionsEnded', 'notify', 'notifications']) {
    assert(page.offers?.includes(offer), `the shell offers ${offer}`);
  }

  const window = await bridge('GET', '/window');
  assert(window.open && window.page, 'the window is open with its page');

  // where the app stands with Windows: its identity, and nothing held or counted on a server that is signed out
  const desktop = await bridge('GET', '/desktop');
  console.log(JSON.stringify(desktop, null, 2));
  assert(desktop.appId === 'cratedig.desktop', "the app's identity is cratedig.desktop");
  assert(typeof desktop.notifications === 'string' && desktop.notifications, 'Windows was asked about notifications');
  assert(desktop.keepingAwake === false, 'the PC is not kept awake while nothing transfers');
  assert(desktop.unread === 0, 'no unread messages are counted');

  // a notification as if a download had finished: it goes out only where Windows allows the app's, and never
  // while the window is looked at; either way the app carries on
  const notified = await bridge('POST', '/notify', 'downloads');
  console.log(JSON.stringify(notified, null, 2));
  assert(typeof notified.sent === 'boolean', 'a notification was sent, or held back');
  assert(
    !notified.sent || (notified.notifications === 'Enabled' && !notified.lookedAt),
    'a notification goes out only where Windows allows it and nobody is looking',
  );
  assert((await bridge('GET', '/window')).page, 'the page is still there after it');

  // connectivity: a runner has no home router, so its silence is the answer; and the firewall's rules read
  const net = await until('the router port settled', 60, async () => {
    const answer = await bridge('GET', '/connectivity');
    return answer.router && answer.router.status !== 'opening' && answer.firewall ? answer : null;
  });
  console.log(JSON.stringify(net, null, 2));
  assert(net.listenPort === settings.listenPort, "the router is asked for Soulseek's listening port");
  assert(
    ['noAnswer', 'vpn'].includes(net.router.status),
    `with no router to ask, the router port reads "${net.router.line}"`,
  );
  assert(net.firewall.state !== 'unknown', `Windows Firewall's rules were read: "${net.firewall.line}"`);

  // nothing the setup or Settings drew threw: the app logs what it catches at the top
  const log = await readFile(join(home, 'logs', 'cratedig-shell.log'), 'utf8');
  assert(!log.includes('unhandled:'), "the app's log has no unhandled error");
} else if (mode === 'tempo') {
  const version = process.env.CRATEDIG_SMOKE_HELPER_VERSION?.trim();
  const downloads = process.env.SLSKD_DOWNLOADS_DIR;
  if (!version || !downloads) throw new Error('tempo needs CRATEDIG_SMOKE_HELPER_VERSION and SLSKD_DOWNLOADS_DIR');

  await running('the server running', 60);

  // the server's own log says which helper it found, at start: the line the helper itself gives
  await until("the server's log names the tempo helper", 60, async () => {
    const logs = (await readdir(join(home, 'logs'))).filter((name) => name.startsWith('slskd'));
    for (const name of logs) {
      const text = await readFile(join(home, 'logs', name), 'utf8');
      if (text.split('\n').some((line) => line.includes('Tempo helper') && line.includes(version))) return true;
    }
    return false;
  });

  // a finished download, as far as the server knows: a file in the downloads folder and its record. Written while the
  // server runs, as a download's record is; the server reads each one from the database when asked
  const file = join(downloads, 'click-128.wav');
  await writeFile(file, clickTrack(128, 30));
  const { DatabaseSync } = await import('node:sqlite');
  const database = new DatabaseSync(join(home, 'data', 'transfers.db'));
  // EF Core's SQLite provider keeps a Guid as upper-case text, and looks it up so
  const id = randomUUID().toUpperCase();
  const now = new Date().toISOString().replace('T', ' ').replace('Z', '0000');
  const size = (await readFile(file)).length;
  database
    .prepare(
      `INSERT INTO Transfers (Id, Username, Direction, Filename, LocalFilename, Size, State, StateDescription,
         RequestedAt, EnqueuedAt, StartedAt, EndedAt, BytesTransferred, AverageSpeed, Removed, Attempts)
       VALUES (?, 'smoke', 'Download', ?, ?, ?, 48, 'Completed, Succeeded', ?, ?, ?, ?, ?, 0, 0, 1)`,
    )
    .run(id, 'smoke\\click-128.wav', file, size, now, now, now, now, size);
  database.close();
  console.log(`ok: a finished download of ${file} recorded as ${id}`);

  // the analysis, asked for as the page asks: with the page's own login
  const view = await openPage();
  const analysis = await until('the download analysed', 180, async () => {
    const answer = await view.evaluate(`(async () => {
      const token = sessionStorage.getItem('slskd-token');
      const response = await fetch('/api/v0/player/${id}/analysis', { headers: { Authorization: 'Bearer ' + token } });
      return { status: response.status, body: await response.json() };
    })()`);
    if (answer?.status !== 200) throw new Error(`the analysis answered ${answer?.status}`);
    if (['none', 'unavailable', 'off'].includes(answer.body.state)) throw new Error(`no analysis: ${JSON.stringify(answer.body)}`);
    return answer.body.state === 'ready' ? answer.body : null;
  });
  view.close();

  const provider = analysis.analysis?.provider;
  const bpm = analysis.analysis?.tempo?.bpm;
  console.log(JSON.stringify({ provider, tempo: analysis.analysis?.tempo && { bpm } }, null, 2));
  assert(String(provider?.version ?? '').includes('+t'), `the analysis was made with the tempo helper (${provider?.version})`);
  assert(typeof bpm === 'number' && bpm >= 127.95 && bpm <= 128.05, `the download's BPM reads 128 (${bpm})`);
} else {
  const pid = Number(await readFile(pidFile, 'utf8'));
  const answer = await bridge('POST', '/quit');
  assert(answer.quitting === true, 'Quit was taken');

  const started = Date.now();
  await until('the server gone', 20, () => !alive(pid));
  const seconds = (Date.now() - started) / 1000;
  assert(seconds <= 12, `the server stopped within 10 seconds of Quit (${seconds.toFixed(1)} s)`);
}
