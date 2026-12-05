'use strict';

/*
 * Codex Taskbar Glass - isolated per-account backend.
 *
 * Commands (called by PowerShell 5.1 or a native C# GUI as a child process):
 *   node backend.cjs login <uuid>
 *   node backend.cjs read  <uuid>
 *
 * Every account owns %LOCALAPPDATA%\CodexTaskbarGlass\profiles\<uuid> as its
 * CODEX_HOME. The backend never reads the current user's Codex account, never
 * reads auth.json, never sends a model turn and never consumes reset credits.
 * The only app-server methods used are initialize, initialized,
 * account/login/start, account/login/completed (notification), account/read
 * (login verification only) and account/rateLimits/read (read command).
 *
 * stdout is always exactly one line of ASCII-only JSON so that a Windows
 * console code page cannot corrupt Chinese text; JSON.parse restores it.
 */

const { spawn } = require('node:child_process');
const fsp = require('node:fs/promises');
const path = require('node:path');
const readline = require('node:readline');
const { fileURLToPath } = require('node:url');

const APP_DATA_FOLDER = 'CodexTaskbarGlass';
const UUID_RE = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const LOGIN_TIMEOUT_MS = 5 * 60 * 1000;
// The GUI kills a read after 45 s; keep initialize + rate-limit well inside.
const REQUEST_TIMEOUT_MS = 15 * 1000;
const READ_TIMEOUT_MS = 20 * 1000;
const MAX_RESPONSE_BYTES = 2 * 1024 * 1024;
const CLIENT_INFO = Object.freeze({
  name: 'codex_taskbar_glass',
  title: 'Codex Taskbar Glass',
  version: '1.0.0',
});

class BackendError extends Error {}

/* ------------------------------------------------------------------ */
/* Output                                                              */
/* ------------------------------------------------------------------ */

function safeJson(value) {
  return JSON.stringify(value).replace(/[\u007f-\uffff]/g, (ch) => {
    return '\\u' + ch.charCodeAt(0).toString(16).padStart(4, '0');
  });
}

function writeOutput(value) {
  try {
    process.stdout.write(safeJson(value) + '\n');
  } catch {
    /* The caller closed the pipe; nothing else can be reported. */
  }
}

function publicMessage(error) {
  if (error instanceof BackendError && error.message) return error.message;
  return '操作失败，请稍后重试。';
}

/* ------------------------------------------------------------------ */
/* Paths and environment isolation                                     */
/* ------------------------------------------------------------------ */

function profileDirFor(uuid, env = process.env) {
  if (typeof uuid !== 'string' || !UUID_RE.test(uuid)) {
    throw new BackendError('账号标识无效。');
  }
  const localAppData = env.LOCALAPPDATA;
  if (typeof localAppData !== 'string' || !localAppData.trim()) {
    throw new BackendError('无法确定用户数据目录。');
  }
  const root = path.resolve(localAppData, APP_DATA_FOLDER, 'profiles');
  const dir = path.resolve(root, uuid.toLowerCase());
  // Defensive: the resolved directory must be a direct child of profiles.
  if (path.dirname(dir).toLowerCase() !== root.toLowerCase()) {
    throw new BackendError('账号标识无效。');
  }
  return dir;
}

const AUTH_ENV_NAMES = new Set([
  'CODEX_HOME',
  'OPENAI_API_KEY',
  'OPENAI_API_BASE',
  'OPENAI_BASE_URL',
  'OPENAI_ORG_ID',
  'OPENAI_PROJECT_ID',
  'AZURE_OPENAI_API_KEY',
  'AZURE_OPENAI_ENDPOINT',
  'AZURE_OPENAI_AD_TOKEN',
  'CODEX_API_KEY',
  'CODEX_ACCESS_TOKEN',
  'CODEX_REFRESH_TOKEN',
  'CODEX_ID_TOKEN',
  'CODEX_AUTH_TOKEN',
  'CODEX_ACCOUNT_ID',
  'CODEX_SESSION_TOKEN',
  'CODEX_CLIENT_SECRET',
  'CODEX_AUTH_JSON',
  'CODEX_CREDENTIALS',
  'CHATGPT_API_KEY',
  'CHATGPT_ACCESS_TOKEN',
]);

// Catches names such as MY_OPENAI_API_KEY, GITHUB_TOKEN or CODEX_ACCESS_TOKEN,
// while leaving ordinary system variables (PATH, SystemRoot, TEMP, ...) alone.
const AUTH_ENV_PATTERN =
  /(?:^|_)(?:API_?KEY|ACCESS_?TOKEN|REFRESH_?TOKEN|ID_?TOKEN|AUTH_?TOKEN|SESSION_?TOKEN|TOKEN|KEY|SECRET|PASSWORD|PASSWD|CREDENTIALS?)(?:_|$)/i;

function isAuthEnvName(name) {
  const upper = name.toUpperCase();
  return upper === 'CODEX_HOME' || AUTH_ENV_NAMES.has(upper) || AUTH_ENV_PATTERN.test(upper);
}

function buildChildEnv(profileDir, baseEnv = process.env) {
  const env = {};
  for (const [name, value] of Object.entries(baseEnv)) {
    if (value === undefined || isAuthEnvName(name)) continue;
    env[name] = value;
  }
  env.CODEX_HOME = profileDir;
  return env;
}

/* ------------------------------------------------------------------ */
/* Codex executable discovery                                          */
/* ------------------------------------------------------------------ */

async function isFile(candidate) {
  try {
    const info = await fsp.stat(candidate);
    return info.isFile();
  } catch {
    return false;
  }
}

async function findCodexExecutable(env = process.env) {
  const override = typeof env.CODEX_CLI === 'string' ? env.CODEX_CLI.trim() : '';
  if (override && (await isFile(override))) return override;

  const name = process.platform === 'win32' ? 'codex.exe' : 'codex';
  for (const folder of String(env.PATH || '').split(path.delimiter)) {
    const clean = folder.trim().replace(/^"(.*)"$/, '$1');
    if (!clean) continue;
    const candidate = path.join(clean, name);
    if (await isFile(candidate)) return candidate;
  }

  if (process.platform === 'win32' && typeof env.LOCALAPPDATA === 'string' && env.LOCALAPPDATA) {
    const direct = [
      path.join(env.LOCALAPPDATA, 'Programs', 'codex', name),
      path.join(env.LOCALAPPDATA, 'OpenAI', 'Codex', 'bin', name),
    ];
    for (const candidate of direct) {
      if (await isFile(candidate)) return candidate;
    }
    const binDir = path.join(env.LOCALAPPDATA, 'OpenAI', 'Codex', 'bin');
    try {
      const entries = await fsp.readdir(binDir, { withFileTypes: true });
      const candidates = [];
      for (const entry of entries) {
        if (!entry.isDirectory()) continue;
        const candidate = path.join(binDir, entry.name, name);
        try {
          const info = await fsp.stat(candidate);
          if (info.isFile()) candidates.push({ candidate, modified: info.mtimeMs });
        } catch {
          /* not every install hash directory carries the CLI */
        }
      }
      candidates.sort((a, b) => b.modified - a.modified);
      if (candidates.length) return candidates[0].candidate;
    } catch {
      /* fall through to the safe error below */
    }
  }

  throw new BackendError('未找到已安装的 Codex 命令行。');
}

/* ------------------------------------------------------------------ */
/* Dedicated config.toml: force file credential storage                */
/* ------------------------------------------------------------------ */

async function ensureFileStoreConfig(profileDir) {
  const configPath = path.join(profileDir, 'config.toml');
  let text = '';
  try {
    text = await fsp.readFile(configPath, 'utf8');
  } catch (error) {
    if (error && error.code !== 'ENOENT') throw new BackendError('账号配置无法写入。');
  }
  if (text.charCodeAt(0) === 0xfeff) text = text.slice(1);

  const eol = text.includes('\r\n') ? '\r\n' : '\n';
  const lines = text ? text.split(/\r?\n/) : [];
  // Drop the empty element produced by a final newline so repeated calls stay
  // byte-identical instead of growing the file on every login.
  while (lines.length && lines[lines.length - 1] === '') lines.pop();
  const output = [];
  let inSection = false;
  let replaced = false;

  for (const line of lines) {
    const trimmed = line.trim();
    if (trimmed.startsWith('[')) inSection = true;
    if (!inSection && /^cli_auth_credentials_store\s*=/.test(trimmed)) {
      if (!replaced) {
        output.push('cli_auth_credentials_store = "file"');
        replaced = true;
      }
      continue;
    }
    output.push(line);
  }

  if (!replaced) {
    // A top-level key must appear before the first table section.
    let insertAt = output.findIndex((line) => /^\s*\[/.test(line));
    if (insertAt < 0) insertAt = output.length;
    output.splice(insertAt, 0, 'cli_auth_credentials_store = "file"');
  }

  const next = output.length ? output.join(eol) + eol : '';
  if (next === text) return;

  await fsp.mkdir(profileDir, { recursive: true, mode: 0o700 });
  const tempPath = configPath + '.tmp-' + process.pid;
  await fsp.writeFile(tempPath, next, { encoding: 'utf8', mode: 0o600 });
  await fsp.rename(tempPath, configPath);
}

async function hasAuthFile(profileDir) {
  try {
    const info = await fsp.stat(path.join(profileDir, 'auth.json'));
    return info.isFile() && info.size > 0;
  } catch {
    return false;
  }
}

async function waitForAuthFile(profileDir, timeoutMs = 3000) {
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    if (await hasAuthFile(profileDir)) return true;
    if (Date.now() >= deadline) return false;
    await new Promise((resolve) => setTimeout(resolve, 100));
  }
}

async function sameDirectory(a, b) {
  const normalize = (value) => {
    let candidate = String(value);
    if (candidate.startsWith('file://')) {
      try {
        candidate = fileURLToPath(candidate);
      } catch {
        /* keep the original text and compare conservatively */
      }
    }
    return path
      .resolve(candidate)
      .replace(/^\\\\\?\\/, '')
      .toLowerCase()
      .replace(/[\\/]+$/, '');
  };
  try {
    const [left, right] = await Promise.all([fsp.realpath(a), fsp.realpath(b)]);
    return normalize(left) === normalize(right);
  } catch {
    return normalize(a) === normalize(b);
  }
}

/* ------------------------------------------------------------------ */
/* JSON-RPC over app-server stdio                                      */
/* ------------------------------------------------------------------ */

function connectAppServer(child) {
  const lines = readline.createInterface({ input: child.stdout, crlfDelay: Infinity });
  const pending = new Map();
  const listeners = new Set();
  const lastNotifications = new Map();
  let nextId = 1;
  let closedMessage = null;
  let receivedBytes = 0;

  const failAll = (message) => {
    if (closedMessage) return;
    closedMessage = message;
    for (const [id, entry] of pending) {
      clearTimeout(entry.timer);
      pending.delete(id);
      entry.reject(new BackendError(message));
    }
    for (const listener of listeners) {
      try {
        listener({ type: 'closed', message });
      } catch {
        /* listener errors must not break transport handling */
      }
    }
  };

  child.on('error', () => failAll('无法启动 Codex 命令行。'));
  child.on('exit', () => failAll('Codex 命令行已退出。'));
  child.stdin.on('error', () => failAll('Codex 命令行连接已断开。'));
  // Never retain stderr: it may contain local paths or account metadata.
  if (child.stderr && typeof child.stderr.resume === 'function') child.stderr.resume();

  child.stdout.on('data', (chunk) => {
    receivedBytes += chunk.length;
    if (receivedBytes > MAX_RESPONSE_BYTES) failAll('Codex 返回内容过大。');
  });

  lines.on('line', (line) => {
    let message;
    try {
      message = JSON.parse(line);
    } catch {
      return;
    }
    if (!message || typeof message !== 'object' || Array.isArray(message)) return;

    if (message.id !== undefined && message.id !== null && pending.has(message.id)) {
      const entry = pending.get(message.id);
      pending.delete(message.id);
      clearTimeout(entry.timer);
      if (message.error) entry.reject(new BackendError('Codex 返回错误。'));
      else entry.resolve(message.result);
      return;
    }

    if (typeof message.method === 'string') {
      lastNotifications.set(message.method, message.params);
      for (const listener of listeners) {
        try {
          listener({ type: 'notification', method: message.method, params: message.params });
        } catch {
          /* ignore listener errors */
        }
      }
    }
  });

  return {
    get isClosed() {
      return closedMessage !== null;
    },
    request(method, params, timeoutMs = REQUEST_TIMEOUT_MS) {
      if (closedMessage) return Promise.reject(new BackendError(closedMessage));
      const id = nextId++;
      return new Promise((resolve, reject) => {
        const timer = setTimeout(() => {
          pending.delete(id);
          reject(new BackendError('Codex 响应超时。'));
        }, timeoutMs);
        pending.set(id, { resolve, reject, timer });
        try {
          child.stdin.write(JSON.stringify({ id, method, params }) + '\n');
        } catch {
          clearTimeout(timer);
          pending.delete(id);
          reject(new BackendError('Codex 命令行连接已断开。'));
        }
      });
    },
    notify(method, params) {
      if (closedMessage) return;
      try {
        child.stdin.write(JSON.stringify({ method, params }) + '\n');
      } catch {
        /* a broken pipe is surfaced by the exit / stdin error handlers */
      }
    },
    lastNotification(method) {
      return lastNotifications.get(method);
    },
    onEvent(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    close() {
      try {
        lines.close();
        child.stdin.end();
      } catch {
        /* already closed */
      }
    },
  };
}

function windowsSystemBinary(name) {
  const root =
    (typeof process.env.SystemRoot === 'string' && process.env.SystemRoot) ||
    (typeof process.env.windir === 'string' && process.env.windir) ||
    '';
  return root ? path.join(root, 'System32', name) : name;
}

function terminateChild(child, options = {}) {
  if (typeof options.terminateChild === 'function') {
    return Promise.resolve()
      .then(() => options.terminateChild(child))
      .catch(() => undefined);
  }

  const pid = child && child.pid;
  if (process.platform === 'win32' && pid) {
    return new Promise((resolve) => {
      let settled = false;
      const finish = () => {
        if (settled) return;
        settled = true;
        resolve();
      };
      const fallback = () => {
        try {
          if (child && typeof child.kill === 'function') child.kill();
        } catch {
          /* best effort */
        }
        finish();
      };
      try {
        const killer = spawn(windowsSystemBinary('taskkill.exe'), ['/pid', String(pid), '/T', '/F'], {
          windowsHide: true,
          stdio: 'ignore',
          shell: false,
        });
        killer.once('error', fallback);
        killer.once('exit', finish);
        const timer = setTimeout(fallback, 5000);
        if (typeof timer.unref === 'function') timer.unref();
      } catch {
        fallback();
      }
    });
  }

  try {
    if (child && typeof child.kill === 'function') child.kill();
  } catch {
    /* best effort */
  }
  return Promise.resolve();
}

async function withAppServer(profileDir, options, work) {
  const env = options.env || process.env;
  const executable = options.codexExecutable || (await findCodexExecutable(env));
  const spawnImpl = options.spawnImpl || spawn;
  const childEnv = buildChildEnv(profileDir, env);

  let child;
  try {
    child = spawnImpl(
      executable,
      ['-c', 'cli_auth_credentials_store="file"', 'app-server', '--listen', 'stdio://'],
      {
        cwd: profileDir,
        env: childEnv,
        windowsHide: true,
        shell: false,
        stdio: ['pipe', 'pipe', 'pipe'],
      },
    );
  } catch {
    throw new BackendError('无法启动 Codex 命令行。');
  }

  const client = connectAppServer(child);
  try {
    let initResult;
    try {
      initResult = await client.request(
        'initialize',
        { clientInfo: CLIENT_INFO, capabilities: {} },
        REQUEST_TIMEOUT_MS,
      );
    } catch {
      throw new BackendError('Codex 初始化失败。');
    }

    // Newer app-servers report their effective Codex home. If it is not the
    // dedicated profile, stop instead of touching the user's main account.
    if (initResult && typeof initResult.codexHome === 'string' && initResult.codexHome) {
      if (!(await sameDirectory(initResult.codexHome, profileDir))) {
        throw new BackendError('Codex 数据目录未隔离。');
      }
    }

    client.notify('initialized', {});
    return await work({ client, child, executable, childEnv });
  } catch (error) {
    if (error instanceof BackendError) throw error;
    throw new BackendError('操作失败，请稍后重试。');
  } finally {
    client.close();
    await terminateChild(child, options);
  }
}

/* ------------------------------------------------------------------ */
/* Login                                                               */
/* ------------------------------------------------------------------ */

function isOfficialAuthUrl(value) {
  if (typeof value !== 'string') return false;
  let url;
  try {
    url = new URL(value);
  } catch {
    return false;
  }
  if (url.protocol !== 'https:') return false;
  const host = url.hostname.toLowerCase();
  return (
    host === 'chatgpt.com' ||
    host.endsWith('.chatgpt.com') ||
    host === 'openai.com' ||
    host.endsWith('.openai.com')
  );
}

function openExternal(url) {
  return new Promise((resolve, reject) => {
    if (process.platform !== 'win32') {
      reject(new Error('unsupported platform'));
      return;
    }
    let child;
    try {
      child = spawn(windowsSystemBinary('rundll32.exe'), ['url.dll,FileProtocolHandler', url], {
        windowsHide: true,
        shell: false,
        stdio: 'ignore',
      });
    } catch {
      reject(new Error('spawn failed'));
      return;
    }
    child.once('error', () => reject(new Error('open failed')));
    child.once('spawn', () => {
      if (typeof child.unref === 'function') child.unref();
      resolve();
    });
  });
}

function loginEventMatches(params, loginId) {
  if (!params || typeof params !== 'object') return false;
  if (loginId && typeof params.loginId === 'string' && params.loginId !== loginId) return false;
  return true;
}

function waitForLogin(client, loginId, timeoutMs) {
  return new Promise((resolve, reject) => {
    let settled = false;
    let unsubscribe = () => {};
    const timer = setTimeout(() => finish(new BackendError('登录超时，请重试。')), timeoutMs);

    function finish(error) {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      unsubscribe();
      if (error) reject(error);
      else resolve();
    }

    // A completion notification can arrive between login/start and this
    // subscription; the transport keeps the latest notification per method.
    const seen = client.lastNotification('account/login/completed');
    if (loginEventMatches(seen, loginId)) {
      if (seen.success === true) finish();
      else finish(new BackendError('登录未完成或已取消。'));
      return;
    }

    unsubscribe = client.onEvent((event) => {
      if (event.type === 'closed') {
        finish(new BackendError('Codex 命令行已退出。'));
        return;
      }
      if (event.type !== 'notification' || event.method !== 'account/login/completed') return;
      if (!loginEventMatches(event.params, loginId)) return;
      if (event.params.success === true) finish();
      else finish(new BackendError('登录未完成或已取消。'));
    });
  });
}

async function login(uuid, options = {}) {
  const env = options.env || process.env;
  const profileDir = profileDirFor(uuid, env);

  try {
    await fsp.mkdir(profileDir, { recursive: true, mode: 0o700 });
    await ensureFileStoreConfig(profileDir);
  } catch (error) {
    if (error instanceof BackendError) throw error;
    throw new BackendError('账号目录无法创建。');
  }

  return withAppServer(profileDir, options, async ({ client }) => {
    const startedAt = Date.now();
    const startResult = await client.request(
      'account/login/start',
      { type: 'chatgpt' },
      REQUEST_TIMEOUT_MS,
    );

    const authUrl = startResult && startResult.authUrl;
    if (!isOfficialAuthUrl(authUrl)) {
      throw new BackendError('官方登录页面地址无效。');
    }
    const loginId =
      startResult && typeof startResult.loginId === 'string' ? startResult.loginId : null;

    const openUrl = options.openUrl || openExternal;
    try {
      await openUrl(authUrl);
    } catch {
      throw new BackendError('无法打开浏览器，请重试。');
    }

    const remaining = Math.max(
      1000,
      (Number.isFinite(options.timeoutMs) ? options.timeoutMs : LOGIN_TIMEOUT_MS) - (Date.now() - startedAt),
    );
    await waitForLogin(client, loginId, remaining);

    const accountResult = await client.request(
      'account/read',
      { refreshToken: false },
      REQUEST_TIMEOUT_MS,
    );
    const account = accountResult && accountResult.account;
    if (!account || account.type !== 'chatgpt') {
      throw new BackendError('登录未完成，请重试。');
    }

    // Re-assert file storage in case the freshly written profile changed it.
    await ensureFileStoreConfig(profileDir);
    if (!(await waitForAuthFile(profileDir))) {
      throw new BackendError('登录凭据未保存，请重试。');
    }

    return { ok: true };
  });
}

/* ------------------------------------------------------------------ */
/* Rate limit reading                                                  */
/* ------------------------------------------------------------------ */

function isPlainObject(value) {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}

function finiteNumber(value) {
  return typeof value === 'number' && Number.isFinite(value) ? value : null;
}

function roundTwo(value) {
  return Math.round(value * 100) / 100;
}

function durationLabel(minutes) {
  if (minutes === null || minutes <= 0) return null;
  if (minutes % 1440 === 0) return `${minutes / 1440} 天`;
  if (minutes % 60 === 0) return `${minutes / 60} 小时`;
  return `${Math.round(minutes)} 分钟`;
}

function safeBucketLabel(limitName, key) {
  for (const candidate of [limitName, key]) {
    if (typeof candidate !== 'string') continue;
    const label = candidate.trim();
    if (!label || label.length > 40) continue;
    if (!/^[\p{L}\p{N} _.-]+$/u.test(label)) continue;
    if (/\b(?:sk-|bearer)\b/i.test(label)) continue;
    return label;
  }
  return '其他额度';
}

function resetsAtSeconds(value) {
  const seconds = finiteNumber(value);
  if (seconds === null || seconds <= 0) return null;
  // Official app-server already reports seconds. Be tolerant of a future
  // millisecond field without inventing a value when the field is absent.
  const normalized = seconds > 1e12 ? Math.floor(seconds / 1000) : Math.floor(seconds);
  return normalized > 0 ? normalized : null;
}

function normalizeWindows(result) {
  if (!isPlainObject(result)) return [];

  let buckets = [];
  const mapped = result.rateLimitsByLimitId;
  if (isPlainObject(mapped) && Object.keys(mapped).length) {
    buckets = Object.entries(mapped).filter(([, value]) => isPlainObject(value));
    const mainIndex = buckets.findIndex(([key]) => key === 'codex');
    if (mainIndex > 0) buckets.unshift(buckets.splice(mainIndex, 1)[0]);
  }
  if (!buckets.length && isPlainObject(result.rateLimits)) {
    buckets = [['codex', result.rateLimits]];
  }

  const windows = [];
  buckets.forEach(([key, bucket], bucketIndex) => {
    const isMainBucket = bucketIndex === 0 || key === 'codex';
    const prefix = isMainBucket ? null : safeBucketLabel(bucket.limitName, key);
    for (const id of ['primary', 'secondary']) {
      const window = bucket[id];
      if (!isPlainObject(window)) continue;
      const used = finiteNumber(window.usedPercent);
      // Missing usage is unknown, not 0%. Omit the window instead of faking it.
      if (used === null) continue;
      const remaining = roundTwo(Math.max(0, Math.min(100, 100 - used)));
      const label = durationLabel(finiteNumber(window.windowDurationMins))
        || (id === 'primary' ? '主额度' : '次额度');
      windows.push({
        name: prefix ? `${prefix} ${label}` : label,
        remaining,
        resetsAt: resetsAtSeconds(window.resetsAt),
      });
    }
  });
  return windows;
}

function readResetCreditsCount(result) {
  if (!isPlainObject(result)) return null;
  const credits = result.rateLimitResetCredits;
  if (!isPlainObject(credits)) return null;
  const available = credits.availableCount;
  // Only the official summary count is used. Bucket-level or inferred values
  // must never be presented as a real count.
  return typeof available === 'number' && Number.isInteger(available) && available >= 0
    ? available
    : null;
}

function readPlanType(result) {
  if (!isPlainObject(result)) return null;
  const mapped = isPlainObject(result.rateLimitsByLimitId) ? result.rateLimitsByLimitId : {};
  const main = isPlainObject(mapped.codex) ? mapped.codex : Object.values(mapped).find(isPlainObject);
  const value = main?.planType ?? result.rateLimits?.planType;
  return typeof value === 'string' && /^[a-zA-Z][a-zA-Z0-9 _-]{0,39}$/.test(value)
    ? value.trim().toLowerCase() : null;
}

function resetExpiry(result) {
  const count = readResetCreditsCount(result);
  const rows = result?.rateLimitResetCredits?.credits;
  const available = Array.isArray(rows) ? rows.filter(row => row?.status === 'available') : [];
  const dates = available.map(row => resetsAtSeconds(row.expiresAt)).filter(t => t !== null && t < 253402300799);
  return {
    earliestExpiry: count === 0 || !dates.length ? null : Math.min(...dates),
    expiryComplete: count !== null && available.length === count && available.every(row => row.expiresAt === null || resetsAtSeconds(row.expiresAt) > 0),
  };
}

async function readQuota(uuid, options = {}) {
  const env = options.env || process.env;
  const profileDir = profileDirFor(uuid, env);

  if (!(await hasAuthFile(profileDir))) {
    throw new BackendError('该账号尚未登录，请先登录。');
  }

  return withAppServer(profileDir, options, async ({ client }) => {
    const result = await client.request('account/rateLimits/read', {}, READ_TIMEOUT_MS);
    const windows = normalizeWindows(result);
    if (!windows.length) {
      throw new BackendError('未获取到有效额度，请稍后重试。');
    }
    return { ok: true, windows, plan: readPlanType(result), count: readResetCreditsCount(result), ...resetExpiry(result) };
  });
}

/* ------------------------------------------------------------------ */
/* CLI                                                                 */
/* ------------------------------------------------------------------ */

async function main(argv = process.argv.slice(2), options = {}) {
  const [command, uuid] = argv;
  try {
    if (command === 'login') {
      writeOutput(await login(uuid, options));
      return 0;
    }
    if (command === 'read') {
      writeOutput(await readQuota(uuid, options));
      return 0;
    }
    throw new BackendError('用法：node backend.cjs login <账号UUID> 或 read <账号UUID>。');
  } catch (error) {
    writeOutput({ ok: false, error: publicMessage(error) });
    return 1;
  }
}

module.exports = {
  BackendError,
  buildChildEnv,
  ensureFileStoreConfig,
  findCodexExecutable,
  login,
  main,
  normalizeWindows,
  profileDirFor,
  readQuota,
  readResetCreditsCount,
  readPlanType,
  resetExpiry,
  safeJson,
};

if (require.main === module) {
  process.stdout.on('error', () => {});
  main(process.argv.slice(2)).then((code) => {
    process.exitCode = code;
  });
}
