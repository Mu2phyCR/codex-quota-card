'use strict';

/*
 * Backend tests for Codex Taskbar Glass.
 *
 * Run with: node --test test/backend.test.cjs
 * No network, no real Codex login, no real account data. The app-server is a
 * fake child process that speaks only the JSON-RPC messages used by the
 * backend; every profile lives in a fresh temporary directory.
 */

const test = require('node:test');
const assert = require('node:assert/strict');
const { EventEmitter } = require('node:events');
const { PassThrough } = require('node:stream');
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const fsp = require('node:fs/promises');
const os = require('node:os');
const path = require('node:path');

const backend = require('../backend.cjs');

const UUID = 'a1b2c3d4-e5f6-4789-8abc-def012345678';
const BACKEND_PATH = path.join(__dirname, '..', 'backend.cjs');

async function tempDir() {
  return fsp.mkdtemp(path.join(os.tmpdir(), 'ctg-backend-'));
}

function profilePath(localAppData, uuid = UUID) {
  return path.join(localAppData, 'CodexTaskbarGlass', 'profiles', uuid);
}

function makeEnv(localAppData) {
  return {
    LOCALAPPDATA: localAppData,
    PATH: process.env.PATH,
    SystemRoot: process.env.SystemRoot,
    // Credentials that must never reach the isolated app-server.
    OPENAI_API_KEY: 'sk-must-not-leak',
    OPENAI_BASE_URL: 'https://example.invalid',
    CODEX_API_KEY: 'codex-must-not-leak',
    CODEX_ACCESS_TOKEN: 'token-must-not-leak',
    GITHUB_TOKEN: 'token-must-not-leak',
    SAFE_MARKER: 'keep-me',
  };
}

function makeFakeCodex(handler) {
  const child = new EventEmitter();
  child.stdout = new PassThrough();
  child.stderr = new PassThrough();
  child.stdin = new PassThrough();
  child.pid = undefined;
  child.killed = false;
  child.kill = () => {
    child.killed = true;
    child.emit('exit', 0);
  };
  child.methods = [];
  let buffer = '';
  child.stdin.on('data', (chunk) => {
    buffer += chunk.toString('utf8');
    let index;
    while ((index = buffer.indexOf('\n')) >= 0) {
      const line = buffer.slice(0, index);
      buffer = buffer.slice(index + 1);
      if (!line.trim()) continue;
      const message = JSON.parse(line);
      child.methods.push(message.method || `response:${message.id}`);
      handler(message, (reply) => child.stdout.write(JSON.stringify(reply) + '\n'));
    }
  });
  return child;
}

function fakeAppServer({
  profile,
  rateLimits,
  loginSuccess = true,
  authOnLogin = true,
  authUrl = 'https://chatgpt.com/auth/fake?redirect_uri=http%3A%2F%2Flocalhost%3A1455',
}) {
  let loginNotificationTimer = null;
  const child = makeFakeCodex((message, reply) => {
    if (message.method === 'initialize') {
      reply({ id: message.id, result: { codexHome: profile } });
      return;
    }
    if (message.method === 'account/login/start') {
      if (authOnLogin) fs.writeFileSync(path.join(profile, 'auth.json'), '{"fake":"credential"}');
      reply({
        id: message.id,
        result: {
          type: 'chatgpt',
          loginId: 'login-1',
          authUrl,
        },
      });
      loginNotificationTimer = setTimeout(() => {
        child.stdout.write(
          JSON.stringify({
            method: 'account/login/completed',
            params: {
              loginId: 'login-1',
              success: loginSuccess,
              error: loginSuccess ? null : 'cancelled',
            },
          }) + '\n',
        );
      }, 5);
      return;
    }
    if (message.method === 'account/read') {
      reply({ id: message.id, result: { account: { type: 'chatgpt', email: 'fake@example.com' } } });
      return;
    }
    if (message.method === 'account/rateLimits/read') {
      reply({ id: message.id, result: rateLimits });
      return;
    }
    reply({ id: message.id, error: { code: -32601, message: 'unsupported in fixture' } });
  });
  child.stop = () => {
    if (loginNotificationTimer) clearTimeout(loginNotificationTimer);
    child.emit('exit', 0);
  };
  return child;
}

test('safeJson is ASCII-only and round-trips Chinese errors', () => {
  const line = backend.safeJson({ ok: false, error: '账号尚未登录，请先登录。' });
  assert.match(line, /^[\x00-\x7f]+$/);
  assert.equal(JSON.parse(line).error, '账号尚未登录，请先登录。');
});

test('profile paths are a direct child of the profiles folder', () => {
  const localAppData = path.resolve(os.tmpdir(), 'ctg-profile-test');
  const expected = path.resolve(localAppData, 'CodexTaskbarGlass', 'profiles', UUID);
  assert.equal(backend.profileDirFor(UUID, { LOCALAPPDATA: localAppData }), expected);
  assert.equal(
    backend.profileDirFor(UUID.toUpperCase(), { LOCALAPPDATA: localAppData }),
    expected,
  );
  assert.throws(() => backend.profileDirFor('../../escape', { LOCALAPPDATA: localAppData }), /账号标识/);
  assert.throws(() => backend.profileDirFor(UUID, {}), /用户数据目录/);
});

test('child environment drops inherited authentication and pins CODEX_HOME', () => {
  const env = backend.buildChildEnv('C:\\profiles\\one', makeEnv('C:\\Local'));
  assert.equal(env.CODEX_HOME, 'C:\\profiles\\one');
  assert.equal(env.SAFE_MARKER, 'keep-me');
  assert.equal(env.PATH, process.env.PATH);
  for (const name of [
    'OPENAI_API_KEY',
    'OPENAI_BASE_URL',
    'CODEX_API_KEY',
    'CODEX_ACCESS_TOKEN',
    'GITHUB_TOKEN',
  ]) {
    assert.equal(Object.prototype.hasOwnProperty.call(env, name), false, name);
  }
});

test('config.toml forces file storage, preserves sections and is idempotent', async () => {
  const dir = await tempDir();
  const profile = path.join(dir, 'profile');
  await fsp.mkdir(profile, { recursive: true });
  const configPath = path.join(profile, 'config.toml');
  await fsp.writeFile(
    configPath,
    'model = "fixture"\r\ncli_auth_credentials_store = "keyring"\r\n\r\n[projects."fixture"]\r\ntrust_level = "trusted"\r\n',
    'utf8',
  );

  await backend.ensureFileStoreConfig(profile);
  const first = await fsp.readFile(configPath, 'utf8');
  assert.match(first, /^model = "fixture"\r?\ncli_auth_credentials_store = "file"\r?\n/);
  assert.equal((first.match(/cli_auth_credentials_store/g) || []).length, 1);
  assert.match(first, /\[projects\."fixture"\]/);
  assert.match(first, /trust_level = "trusted"/);

  await backend.ensureFileStoreConfig(profile);
  const second = await fsp.readFile(configPath, 'utf8');
  assert.equal(second, first);

  const fresh = path.join(dir, 'fresh');
  await backend.ensureFileStoreConfig(fresh);
  assert.equal(
    await fsp.readFile(path.join(fresh, 'config.toml'), 'utf8'),
    'cli_auth_credentials_store = "file"\n',
  );
});

test('rate-limit normalization keeps the main quota first with real values', () => {
  const main = {
    limitName: 'Codex',
    primary: { usedPercent: 27, windowDurationMins: 300, resetsAt: 1900000000 },
    secondary: { usedPercent: 93, windowDurationMins: 10080, resetsAt: 1900000300 },
  };
  const result = {
    rateLimits: main,
    rateLimitsByLimitId: {
      extra: {
        limitName: 'Extra',
        primary: { usedPercent: 10, windowDurationMins: 60, resetsAt: 1900000100 },
      },
      codex: main,
    },
    rateLimitResetCredits: { availableCount: 4, credits: [{ id: 'x' }] },
  };

  const windows = backend.normalizeWindows(result);
  assert.deepEqual(windows[0], { name: '5 小时', remaining: 73, resetsAt: 1900000000 });
  assert.deepEqual(windows[1], { name: '7 天', remaining: 7, resetsAt: 1900000300 });
  assert.deepEqual(windows[2], { name: 'Extra 1 小时', remaining: 90, resetsAt: 1900000100 });
  assert.equal(backend.readResetCreditsCount(result), 4);
});

test('unknown values stay unknown instead of becoming zero', () => {
  assert.deepEqual(
    backend.normalizeWindows({
      rateLimits: {
        primary: { windowDurationMins: 300, resetsAt: 1900000000 },
        secondary: { usedPercent: null, windowDurationMins: 10080 },
      },
    }),
    [],
  );
  assert.deepEqual(
    backend.normalizeWindows({ rateLimits: { primary: { usedPercent: 50, windowDurationMins: 300 } } }),
    [{ name: '5 小时', remaining: 50, resetsAt: null }],
  );
  assert.equal(backend.readResetCreditsCount({ rateLimits: { primary: { availableCount: 9 } } }), null);
  assert.equal(backend.readResetCreditsCount({ rateLimitResetCredits: { availableCount: null } }), null);
  assert.equal(backend.readResetCreditsCount({ rateLimitResetCredits: { availableCount: 0.5 } }), null);
  assert.equal(backend.readResetCreditsCount({ rateLimitResetCredits: { availableCount: 0 } }), 0);
});

test('login isolates the profile, forces file storage, opens the official page and verifies success', async () => {
  const localAppData = await tempDir();
  const env = makeEnv(localAppData);
  const profile = profilePath(localAppData);
  let captured = null;
  let opened = [];
  let fake = null;

  const spawnImpl = (executable, args, options) => {
    captured = { executable, args, options };
    fake = fakeAppServer({ profile: options.cwd, rateLimits: null });
    return fake;
  };

  const result = await backend.login(UUID, {
    env,
    codexExecutable: 'C:\\fake\\codex.exe',
    spawnImpl,
    openUrl: async (url) => opened.push(url),
    terminateChild: async () => {},
    timeoutMs: 3000,
  });

  assert.deepEqual(result, { ok: true });
  assert.ok(captured);
  assert.equal(captured.executable, 'C:\\fake\\codex.exe');
  assert.deepEqual(captured.args, [
    '-c',
    'cli_auth_credentials_store="file"',
    'app-server',
    '--listen',
    'stdio://',
  ]);
  assert.equal(captured.options.cwd, profile);
  assert.equal(captured.options.env.CODEX_HOME, profile);
  assert.equal(captured.options.env.OPENAI_API_KEY, undefined);
  assert.equal(captured.options.env.CODEX_API_KEY, undefined);
  assert.equal(captured.options.env.OPENAI_BASE_URL, undefined);
  assert.equal(captured.options.env.SAFE_MARKER, 'keep-me');
  assert.equal(opened.length, 1);
  assert.equal(opened[0].startsWith('https://chatgpt.com/'), true);
  assert.ok(fs.existsSync(path.join(profile, 'auth.json')));
  assert.match(await fsp.readFile(path.join(profile, 'config.toml'), 'utf8'), /cli_auth_credentials_store = "file"/);

  assert.deepEqual(fake.methods.slice(0, 2), ['initialize', 'initialized']);
  assert.ok(fake.methods.includes('account/login/start'));
  assert.ok(fake.methods.includes('account/read'));
  assert.equal(fake.methods.includes('account/rateLimits/read'), false);
  assert.equal(fake.methods.includes('consume'), false);
  fake.stop();
});

test('login reports failure without leaking details', async () => {
  const localAppData = await tempDir();
  const env = makeEnv(localAppData);
  const profile = profilePath(localAppData);
  let fake = null;
  const spawnImpl = (executable, args, options) => {
    fake = fakeAppServer({ profile: options.cwd, rateLimits: null, loginSuccess: false });
    return fake;
  };

  await assert.rejects(
    backend.login(UUID, {
      env,
      codexExecutable: 'C:\\fake\\codex.exe',
      spawnImpl,
      openUrl: async () => {},
      terminateChild: async () => {},
      timeoutMs: 3000,
    }),
    (error) => {
      assert.equal(error.message, '登录未完成或已取消。');
      assert.doesNotMatch(error.message, /C:\\|fake@example|token/i);
      return true;
    },
  );
  fake.stop();
});

test('login refuses a non-official auth URL before opening a browser', async () => {
  const localAppData = await tempDir();
  let opened = 0;
  let fake = null;
  const spawnImpl = (executable, args, options) => {
    fake = fakeAppServer({
      profile: options.cwd,
      rateLimits: null,
      authUrl: 'https://example.invalid/auth',
    });
    return fake;
  };

  await assert.rejects(
    backend.login(UUID, {
      env: makeEnv(localAppData),
      codexExecutable: 'C:\\fake\\codex.exe',
      spawnImpl,
      openUrl: async () => {
        opened += 1;
      },
      terminateChild: async () => {},
      timeoutMs: 3000,
    }),
    /官方登录页面/,
  );
  assert.equal(opened, 0);
  fake.stop();
});

test('read returns one verified payload and never asks for account identity', async () => {
  const localAppData = await tempDir();
  const env = makeEnv(localAppData);
  const profile = profilePath(localAppData);
  await fsp.mkdir(profile, { recursive: true });
  await fsp.writeFile(path.join(profile, 'auth.json'), '{}', 'utf8');

  const rateLimits = {
    rateLimits: {
      primary: { usedPercent: 27, windowDurationMins: 300, resetsAt: 1900000000 },
      secondary: { usedPercent: 93, windowDurationMins: 10080, resetsAt: 1900000300 },
    },
    rateLimitResetCredits: { availableCount: 2 },
  };

  let fake = null;
  let captured = null;
  const spawnImpl = (executable, args, options) => {
    captured = { executable, args, options };
    fake = fakeAppServer({ profile: options.cwd, rateLimits });
    return fake;
  };

  const result = await backend.readQuota(UUID, {
    env,
    codexExecutable: 'C:\\fake\\codex.exe',
    spawnImpl,
    terminateChild: async () => {},
  });

  assert.deepEqual(result, {
    ok: true,
    windows: [
      { name: '5 小时', remaining: 73, resetsAt: 1900000000 },
      { name: '7 天', remaining: 7, resetsAt: 1900000300 },
    ],
    count: 2, plan: null, earliestExpiry: null, expiryComplete: false,
  });
  assert.deepEqual(fake.methods, ['initialize', 'initialized', 'account/rateLimits/read']);
  assert.equal(captured.options.cwd, profile);
  assert.equal(captured.options.env.CODEX_HOME, profile);
  fake.stop();
});

test('read refuses an account that was never logged in and never starts Codex', async () => {
  const localAppData = await tempDir();
  let spawned = false;
  await assert.rejects(
    backend.readQuota(UUID, {
      env: makeEnv(localAppData),
      codexExecutable: 'C:\\fake\\codex.exe',
      spawnImpl: () => {
        spawned = true;
        throw new Error('must not spawn');
      },
    }),
    /该账号尚未登录/,
  );
  assert.equal(spawned, false);
});

test('read rejects an empty rate-limit payload instead of returning zero', async () => {
  const localAppData = await tempDir();
  const profile = profilePath(localAppData);
  await fsp.mkdir(profile, { recursive: true });
  await fsp.writeFile(path.join(profile, 'auth.json'), '{}', 'utf8');
  let fake = null;

  await assert.rejects(
    backend.readQuota(UUID, {
      env: makeEnv(localAppData),
      codexExecutable: 'C:\\fake\\codex.exe',
      spawnImpl: (executable, args, options) => {
        fake = fakeAppServer({ profile: options.cwd, rateLimits: { rateLimits: {} } });
        return fake;
      },
      terminateChild: async () => {},
    }),
    /未获取到有效额度/,
  );
  fake.stop();
});

test('CLI prints exactly one ASCII JSON line for invalid input', async () => {
  const localAppData = await tempDir();
  const child = spawn(process.execPath, [BACKEND_PATH, 'read', 'not-a-uuid'], {
    env: { ...process.env, LOCALAPPDATA: localAppData },
    windowsHide: true,
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  let stdout = '';
  let stderr = '';
  child.stdout.on('data', (chunk) => {
    stdout += chunk.toString('utf8');
  });
  child.stderr.on('data', (chunk) => {
    stderr += chunk.toString('utf8');
  });
  const code = await new Promise((resolve) => child.on('exit', resolve));

  assert.equal(code, 1);
  assert.equal(stderr, '');
  assert.match(stdout, /^[\x00-\x7f]+\r?\n$/);
  const lines = stdout.trimEnd().split(/\r?\n/);
  assert.equal(lines.length, 1);
  const payload = JSON.parse(lines[0]);
  assert.equal(payload.ok, false);
  assert.equal(payload.error, '账号标识无效。');
});

test('CLI reports an unknown profile as not logged in, without touching Codex', async () => {
  const localAppData = await tempDir();
  const child = spawn(process.execPath, [BACKEND_PATH, 'read', UUID], {
    env: { ...process.env, LOCALAPPDATA: localAppData, CODEX_CLI: path.join(localAppData, 'missing.exe') },
    windowsHide: true,
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  let stdout = '';
  child.stdout.on('data', (chunk) => {
    stdout += chunk.toString('utf8');
  });
  const code = await new Promise((resolve) => child.on('exit', resolve));

  assert.equal(code, 1);
  const payload = JSON.parse(stdout.trim());
  assert.equal(payload.ok, false);
  assert.equal(payload.error, '该账号尚未登录，请先登录。');
});

test('credit expiration uses available credits, distinguishes partial and complete details', () => {
  const expiry=(count,credits)=>backend.resetExpiry({rateLimitResetCredits:{availableCount:count,credits}});
  const rows=[{status:'available',expiresAt:200},{status:'available',expiresAt:100},{status:'redeemed',expiresAt:50}];
  assert.deepEqual(expiry(2,rows),{earliestExpiry:100,expiryComplete:true});
  assert.deepEqual(expiry(3,rows),{earliestExpiry:100,expiryComplete:false});
  assert.deepEqual(expiry(1,null),{earliestExpiry:null,expiryComplete:false});
  assert.deepEqual(expiry(1,[{status:'available',expiresAt:null}]),{earliestExpiry:null,expiryComplete:true});
});

test('plan uses main Codex limits with legacy fallback and rejects invalid values', () => {
  assert.equal(backend.readPlanType({rateLimitsByLimitId:{extra:{planType:'free'},codex:{planType:'Pro'}},rateLimits:{planType:'plus'}}),'pro');
  assert.equal(backend.readPlanType({rateLimits:{planType:'Plus'}}),'plus');
  for(const planType of [null,{},123,'<bad>','']) assert.equal(backend.readPlanType({rateLimits:{planType}}),null);
  assert.equal(backend.readPlanType({}),null);
});
