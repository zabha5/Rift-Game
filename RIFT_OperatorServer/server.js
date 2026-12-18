'use strict';

const http = require('http');
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const os = require('os');
const { execFile, spawn } = require('child_process');

const ROOT = __dirname;
const DATA_DIR = path.join(ROOT, 'data');
const PUBLIC_DIR = path.join(ROOT, 'public');
const HEADSETS_FILE = path.join(DATA_DIR, 'headsets.json');
const HISTORY_FILE = path.join(DATA_DIR, 'match_history.json');
const CONFIG_FILE = path.join(ROOT, 'config.json');

fs.mkdirSync(DATA_DIR, { recursive: true });

const config = Object.assign({
  port: 8080,
  operatorPin: '4096',
  unityMatchServerHost: '127.0.0.1',
  unityMatchServerPort: 7777,
  pcGameExePath: '../RIFT_RobotInvasion/Builds/Windows/RIFT_RobotInvasion.exe',
  questApkPath: '../RIFT_RobotInvasion/Builds/Android/RIFT_Quest3S.apk',
  questPackageName: 'com.riftstudios.riftrobotinvasion',
  adbPath: '',
  headsetOfflineTimeoutSeconds: 15
}, fs.existsSync(CONFIG_FILE) ? JSON.parse(fs.readFileSync(CONFIG_FILE, 'utf8')) : {});

const PORT = Number(process.env.RIFT_API_PORT || config.port || 8080);
const OPERATOR_PIN = String(process.env.RIFT_OPERATOR_PIN || config.operatorPin || '4096');
const PC_GAME_EXE = path.resolve(ROOT, config.pcGameExePath);
const QUEST_APK_PATH = path.resolve(ROOT, config.questApkPath);

const SESSION_SECRET = crypto.randomBytes(32).toString('hex');
const activeTokens = new Map();

let headsets = loadJson(HEADSETS_FILE, []);
let matchHistory = loadJson(HISTORY_FILE, []);
let currentMatch = createEmptyMatch();
let pendingServerCommand = null;
let commandSeq = 0;

// Track PC Standalone App Process (PC Single-Player OR 3D Waiting Room Preview OR VR Arena Preview)
let pcGameState = {
  mode: 'PC_SINGLEPLAYER_ONLY',
  activeScene: null,
  exePath: PC_GAME_EXE,
  exeExists: fs.existsSync(PC_GAME_EXE),
  running: false,
  pid: null,
  startedAt: null
};

// Track USB Debugging (ADB) Devices
let lastUsbDevices = [];

const sseClients = new Set();

function loadJson(filePath, fallback) {
  try {
    if (fs.existsSync(filePath)) return JSON.parse(fs.readFileSync(filePath, 'utf8'));
  } catch (err) {
    console.error(`[RIFT API] Failed loading ${filePath}:`, err.message);
  }
  return fallback;
}

function saveJson(filePath, data) {
  fs.writeFileSync(filePath, JSON.stringify(data, null, 2), 'utf8');
}

function createEmptyMatch() {
  return {
    matchId: null,
    platform: 'VR_ONLY',
    status: 'IDLE',
    mode: 'TimedTeamBattle',
    arena: 'VR_Arena_PvP',
    durationMinutes: 5,
    maxPlayers: 8,
    teamSize: 4,
    playerHealth: 100,
    respawnDelay: 5,
    scoreLimit: 25,
    friendlyFire: false,
    teamAScore: 0,
    teamBScore: 0,
    remainingSeconds: 300,
    winner: 'None',
    startedAt: null,
    endedAt: null,
    players: []
  };
}

function getLocalLanIp() {
  const nets = os.networkInterfaces();
  for (const iface of Object.values(nets)) {
    for (const addr of iface || []) {
      if (addr.family === 'IPv4' && !addr.internal) return addr.address;
    }
  }
  return '127.0.0.1';
}

function resolveAdbBinary() {
  const candidates = [];
  if (config.adbPath) candidates.push(config.adbPath);
  if (process.env.LOCALAPPDATA) {
    candidates.push(path.join(process.env.LOCALAPPDATA, 'Android', 'Sdk', 'platform-tools', 'adb.exe'));
  }
  candidates.push('C:\\Program Files\\Unity\\Hub\\Editor\\6000.6.10f1\\Editor\\Data\\PlaybackEngines\\AndroidPlayer\\SDK\\platform-tools\\adb.exe');
  candidates.push('C:\\Program Files\\Unity\\Hub\\Editor\\6000.3.29f1\\Editor\\Data\\PlaybackEngines\\AndroidPlayer\\SDK\\platform-tools\\adb.exe');
  candidates.push('C:\\Android\\platform-tools\\adb.exe');

  for (const p of candidates) {
    if (p && fs.existsSync(p)) return p;
  }
  return 'adb'; // fallback to PATH
}

function runExec(bin, args, timeoutMs = 10000) {
  return new Promise(resolve => {
    execFile(bin, args, { timeout: timeoutMs, windowsHide: true }, (err, stdout, stderr) => {
      resolve({
        ok: !err,
        code: err ? err.code : 0,
        error: err ? err.message : null,
        stdout: (stdout || '').trim(),
        stderr: (stderr || '').trim()
      });
    });
  });
}

async function checkPcGameRunning() {
  pcGameState.exeExists = fs.existsSync(PC_GAME_EXE);
  if (process.platform === 'win32') {
    const r = await runExec('tasklist', ['/FI', 'IMAGENAME eq RIFT_RobotInvasion.exe', '/FO', 'CSV', '/NH'], 3000);
    if (r.ok && r.stdout.includes('RIFT_RobotInvasion.exe')) {
      const m = r.stdout.match(/"RIFT_RobotInvasion\.exe","(\d+)"/i);
      const wasRunning = pcGameState.running;
      pcGameState.running = true;
      pcGameState.pid = m ? Number(m[1]) : pcGameState.pid;
      if (!wasRunning) broadcastState();
      return;
    }
  }
  if (pcGameState.running) {
    pcGameState.running = false;
    pcGameState.pid = null;
    broadcastState();
  }
}

setInterval(checkPcGameRunning, 4000);
checkPcGameRunning();

function issueToken() {
  const raw = crypto.randomBytes(24).toString('hex');
  const sig = crypto.createHmac('sha256', SESSION_SECRET).update(raw).digest('hex');
  const token = `${raw}.${sig}`;
  activeTokens.set(token, { expiresAt: Date.now() + 12 * 3600 * 1000 });
  return token;
}

function verifyToken(req) {
  const auth = req.headers['authorization'] || '';
  const token = auth.startsWith('Bearer ') ? auth.slice(7).trim() : (req.headers['x-operator-token'] || '');
  if (!token || !activeTokens.has(token)) return false;
  const info = activeTokens.get(token);
  if (Date.now() > info.expiresAt) { activeTokens.delete(token); return false; }
  return true;
}

function refreshHeadsetOnlineStatus() {
  const now = Date.now();
  const timeoutMs = (config.headsetOfflineTimeoutSeconds || 15) * 1000;
  let changed = false;
  for (const h of headsets) {
    const isOnline = (now - (h.lastSeenMs || 0)) <= timeoutMs;
    if (h.online !== isOnline) {
      h.online = isOnline;
      if (!isOnline) { h.appRunning = false; h.waitingRoomState = 'OFFLINE'; }
      changed = true;
    }
  }
  if (changed) broadcastState();
}

setInterval(refreshHeadsetOnlineStatus, 3000);

function getSnapshot() {
  const adbBin = resolveAdbBinary();
  return {
    serverInfo: {
      lanIp: getLocalLanIp(),
      apiPort: PORT,
      dashboardUrl: `http://${getLocalLanIp()}:${PORT}`,
      matchServerHost: config.unityMatchServerHost === '127.0.0.1' ? getLocalLanIp() : config.unityMatchServerHost,
      matchServerPort: config.unityMatchServerPort,
      adbDetected: adbBin !== 'adb' && fs.existsSync(adbBin),
      adbPath: adbBin,
      questApkExists: fs.existsSync(QUEST_APK_PATH),
      questApkPath: QUEST_APK_PATH
    },
    pcGame: pcGameState,
    headsets,
    usbDevices: lastUsbDevices,
    currentMatch,
    historyCount: matchHistory.length,
    recentHistory: matchHistory.slice(0, 25),
    timestamp: new Date().toISOString()
  };
}

function broadcastState() {
  const payload = `data: ${JSON.stringify(getSnapshot())}\n\n`;
  for (const res of sseClients) {
    try { res.write(payload); } catch { sseClients.delete(res); }
  }
}

function sendJson(res, status, obj) {
  const body = JSON.stringify(obj);
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
    'Access-Control-Allow-Origin': '*',
    'Access-Control-Allow-Headers': 'Content-Type, Authorization, X-Operator-Token',
    'Access-Control-Allow-Methods': 'GET, POST, DELETE, OPTIONS'
  });
  res.end(body);
}

function readBody(req) {
  return new Promise((resolve, reject) => {
    let data = '';
    req.on('data', chunk => {
      data += chunk;
      if (data.length > 1024 * 1024) { reject(new Error('Body too large')); req.destroy(); }
    });
    req.on('end', () => {
      if (!data) return resolve({});
      try { resolve(JSON.parse(data)); }
      catch { reject(new Error('Invalid JSON body')); }
    });
  });
}

function queueServerCommand(type, payload) {
  commandSeq++;
  pendingServerCommand = { seq: commandSeq, type, payload, issuedAt: new Date().toISOString() };
  return pendingServerCommand;
}

function saveMatchToHistory(matchSummary) {
  if (!matchSummary || !matchSummary.matchId) return;
  const idx = matchHistory.findIndex(m => m.matchId === matchSummary.matchId);
  if (idx >= 0) matchHistory[idx] = matchSummary;
  else matchHistory.unshift(matchSummary);
  if (matchHistory.length > 200) matchHistory = matchHistory.slice(0, 200);
  saveJson(HISTORY_FILE, matchHistory);
}

function generateMatchId() {
  const d = new Date();
  const pad = n => String(n).padStart(2, '0');
  const rand = crypto.randomBytes(2).toString('hex').toUpperCase();
  return `RIFT-VR-${d.getFullYear()}${pad(d.getMonth() + 1)}${pad(d.getDate())}-${pad(d.getHours())}${pad(d.getMinutes())}-${rand}`;
}

function serveStatic(req, res, pathname) {
  let filePath = pathname === '/' ? '/index.html' : pathname;
  filePath = path.normalize(filePath).replace(/^(\.\.[/\\])+/, '');
  const abs = path.join(PUBLIC_DIR, filePath);
  if (!abs.startsWith(PUBLIC_DIR) || !fs.existsSync(abs) || fs.statSync(abs).isDirectory()) {
    res.writeHead(404); res.end('Not found'); return;
  }
  const ext = path.extname(abs).toLowerCase();
  const mime = {
    '.html': 'text/html; charset=utf-8',
    '.css': 'text/css; charset=utf-8',
    '.js': 'application/javascript; charset=utf-8',
    '.json': 'application/manifest+json; charset=utf-8',
    '.webmanifest': 'application/manifest+json; charset=utf-8',
    '.svg': 'image/svg+xml',
    '.png': 'image/png'
  }[ext] || 'application/octet-stream';
  res.writeHead(200, { 'Content-Type': mime, 'Cache-Control': 'no-cache' });
  fs.createReadStream(abs).pipe(res);
}

async function scanUsbDevices() {
  const adb = resolveAdbBinary();
  const res = await runExec(adb, ['devices', '-l'], 6000);
  if (!res.ok) {
    lastUsbDevices = [];
    return {
      ok: false,
      adbAvailable: false,
      adbPath: adb,
      message: 'ADB (Android Debug Bridge) was not found. Install Unity Android Build Support or Android Platform Tools, then enable USB Debugging on your Quest 3S / Android tablet.',
      devices: []
    };
  }

  const lines = res.stdout.split(/\r?\n/).slice(1).map(l => l.trim()).filter(Boolean);
  const found = [];

  for (const line of lines) {
    const parts = line.split(/\s+/);
    const serial = parts[0];
    const state = parts[1] || 'unknown';
    const modelMatch = line.match(/model:([^\s]+)/);
    let model = modelMatch ? modelMatch[1].replace(/_/g, ' ') : 'Android Device';
    let battery = -1;
    let appInstalled = false;
    let wifiIp = '';

    if (state === 'device') {
      const mRes = await runExec(adb, ['-s', serial, 'shell', 'getprop', 'ro.product.model'], 3000);
      if (mRes.ok && mRes.stdout) model = mRes.stdout;

      const bRes = await runExec(adb, ['-s', serial, 'shell', 'dumpsys', 'battery'], 3000);
      if (bRes.ok) {
        const bm = bRes.stdout.match(/level:\s*(\d+)/i);
        if (bm) battery = Number(bm[1]);
      }

      const pRes = await runExec(adb, ['-s', serial, 'shell', 'pm', 'list', 'packages', config.questPackageName], 3000);
      appInstalled = pRes.ok && pRes.stdout.includes(config.questPackageName);

      const ipRes = await runExec(adb, ['-s', serial, 'shell', 'ip', 'route'], 3000);
      if (ipRes.ok) {
        const ipm = ipRes.stdout.match(/src\s+(\d+\.\d+\.\d+\.\d+)/);
        if (ipm) wifiIp = ipm[1];
      }
    }

    const isQuest = /quest|oculus|eureka|panther|hollywood/i.test(model);
    found.push({
      serial,
      state,
      model,
      deviceType: isQuest ? 'VR_HEADSET' : 'ANDROID_TABLET',
      batteryPercent: battery,
      appInstalled,
      wifiIp
    });
  }

  lastUsbDevices = found;
  broadcastState();
  return { ok: true, adbAvailable: true, adbPath: adb, devices: found };
}

const server = http.createServer(async (req, res) => {
  const urlObj = new URL(req.url, `http://${req.headers.host || 'localhost'}`);
  const pathname = urlObj.pathname;

  if (req.method === 'OPTIONS') {
    res.writeHead(204, {
      'Access-Control-Allow-Origin': '*',
      'Access-Control-Allow-Headers': 'Content-Type, Authorization, X-Operator-Token',
      'Access-Control-Allow-Methods': 'GET, POST, DELETE, OPTIONS'
    });
    res.end();
    return;
  }

  if (req.method === 'GET' && !pathname.startsWith('/api/')) {
    serveStatic(req, res, pathname);
    return;
  }

  try {
    if (req.method === 'GET' && pathname === '/api/health') {
      return sendJson(res, 200, { ok: true, service: 'RIFT Operator Command API', lanIp: getLocalLanIp(), port: PORT });
    }

    if (req.method === 'POST' && pathname === '/api/auth/login') {
      const body = await readBody(req);
      if (String(body.pin || '') !== OPERATOR_PIN) {
        return sendJson(res, 401, { ok: false, error: 'Invalid operator PIN.' });
      }
      return sendJson(res, 200, { ok: true, token: issueToken() });
    }

    if (req.method === 'GET' && pathname === '/api/events') {
      const qTok = urlObj.searchParams.get('token');
      if (qTok) req.headers['x-operator-token'] = qTok;
      if (!verifyToken(req)) return sendJson(res, 401, { ok: false, error: 'Unauthorized' });

      res.writeHead(200, {
        'Content-Type': 'text/event-stream',
        'Cache-Control': 'no-cache',
        'Connection': 'keep-alive',
        'Access-Control-Allow-Origin': '*'
      });
      res.write(`data: ${JSON.stringify(getSnapshot())}\n\n`);
      sseClients.add(res);
      req.on('close', () => sseClients.delete(res));
      return;
    }

    // --- VR HEADSET HEARTBEAT (Quest 3S Waiting Room / Match Client) ---
    if (req.method === 'POST' && pathname === '/api/device/heartbeat') {
      const b = await readBody(req);
      const deviceId = String(b.deviceId || '').trim();
      if (!deviceId) return sendJson(res, 400, { ok: false, error: 'deviceId is required' });

      let h = headsets.find(x => x.deviceId === deviceId);
      if (!h) {
        h = {
          deviceId,
          name: b.name || `Quest3S-Bay${headsets.length + 1}`,
          ipAddress: b.ipAddress || req.socket.remoteAddress || '',
          online: true,
          batteryPercent: typeof b.batteryPercent === 'number' ? Math.round(b.batteryPercent) : -1,
          appInstalled: true,
          appRunning: true,
          currentPlayer: b.playerName || `Soldier_${headsets.length + 1}`,
          team: 'Unassigned',
          waitingRoomState: b.ready ? 'READY' : 'WAITING_ROOM',
          currentMatchId: null,
          ready: Boolean(b.ready),
          lastSeenMs: Date.now(),
          identifyNonce: 0
        };
        headsets.push(h);
      } else {
        if (b.name && !h.customNameLocked) h.name = b.name;
        if (b.ipAddress) h.ipAddress = b.ipAddress;
        if (typeof b.batteryPercent === 'number') h.batteryPercent = Math.round(b.batteryPercent);
        if (b.playerName && !h.customPlayerLocked) h.currentPlayer = b.playerName;
        h.online = true;
        h.appInstalled = true;
        h.appRunning = b.appRunning !== false;
        h.ready = Boolean(b.ready);
        h.waitingRoomState = h.currentMatchId ? 'IN_MATCH' : (h.ready ? 'READY' : 'WAITING_ROOM');
        h.lastSeenMs = Date.now();
      }

      saveJson(HEADSETS_FILE, headsets);
      broadcastState();

      return sendJson(res, 200, {
        ok: true,
        assignment: {
          deviceId: h.deviceId,
          headsetName: h.name,
          playerName: h.currentPlayer,
          team: h.team,
          matchId: h.currentMatchId,
          identifyNonce: h.identifyNonce || 0
        },
        matchServer: {
          host: config.unityMatchServerHost === '127.0.0.1' ? getLocalLanIp() : config.unityMatchServerHost,
          port: config.unityMatchServerPort
        },
        activeMatch: currentMatch.status === 'COUNTDOWN' || currentMatch.status === 'ACTIVE' || currentMatch.status === 'PAUSED'
          ? {
              matchId: currentMatch.matchId,
              status: currentMatch.status,
              mode: currentMatch.mode,
              arena: currentMatch.arena,
              shouldJoin: h.team === 'Blue' || h.team === 'Red'
            }
          : null
      });
    }

    // --- UNITY AUTHORITATIVE VR MATCH SERVER ENDPOINTS ---
    if (req.method === 'GET' && pathname === '/api/server/command') {
      const since = Number(urlObj.searchParams.get('since') || 0);
      const cmd = pendingServerCommand && pendingServerCommand.seq > since ? pendingServerCommand : null;
      return sendJson(res, 200, { ok: true, command: cmd, currentMatch });
    }

    if (req.method === 'POST' && pathname === '/api/server/telemetry') {
      const b = await readBody(req);
      if (b.matchId && currentMatch.matchId && b.matchId !== currentMatch.matchId) {
        return sendJson(res, 200, { ok: true, ignored: true });
      }
      if (b.status) currentMatch.status = b.status;
      if (typeof b.teamAScore === 'number') currentMatch.teamAScore = b.teamAScore;
      if (typeof b.teamBScore === 'number') currentMatch.teamBScore = b.teamBScore;
      if (typeof b.remainingSeconds === 'number') currentMatch.remainingSeconds = Math.max(0, b.remainingSeconds);
      if (b.winner) currentMatch.winner = b.winner;
      if (Array.isArray(b.players)) currentMatch.players = b.players;

      broadcastState();
      return sendJson(res, 200, { ok: true });
    }

    if (req.method === 'POST' && pathname === '/api/server/match-result') {
      const b = await readBody(req);
      currentMatch.status = 'ENDED';
      currentMatch.endedAt = new Date().toISOString();
      if (typeof b.teamAScore === 'number') currentMatch.teamAScore = b.teamAScore;
      if (typeof b.teamBScore === 'number') currentMatch.teamBScore = b.teamBScore;
      if (b.winner) currentMatch.winner = b.winner;
      if (Array.isArray(b.players)) currentMatch.players = b.players;

      saveMatchToHistory(Object.assign({}, currentMatch));
      for (const h of headsets) {
        h.currentMatchId = null;
        if (h.online) h.waitingRoomState = 'WAITING_ROOM';
      }
      saveJson(HEADSETS_FILE, headsets);
      broadcastState();
      return sendJson(res, 200, { ok: true });
    }

    // =========================================================================
    // PROTECTED OPERATOR ENDPOINTS
    // =========================================================================
    if (!verifyToken(req)) {
      return sendJson(res, 401, { ok: false, error: 'Operator authentication required.' });
    }

    if (req.method === 'GET' && pathname === '/api/state') {
      return sendJson(res, 200, { ok: true, state: getSnapshot() });
    }

    if (req.method === 'GET' && pathname === '/api/history') {
      return sendJson(res, 200, { ok: true, history: matchHistory });
    }

    // --- PC STANDALONE SINGLE-PLAYER LAUNCHER (Directly launches RIFT_RobotInvasion.exe) ---
    if (req.method === 'GET' && pathname === '/api/pc-game/status') {
      await checkPcGameRunning();
      return sendJson(res, 200, { ok: true, pcGame: pcGameState });
    }

    if (req.method === 'POST' && pathname === '/api/pc-game/launch') {
      const b = await readBody(req);
      const requestedScene = ['Arena_Main', 'VR_Lobby', 'VR_Arena_PvP'].includes(b.scene) ? b.scene : 'Arena_Main';
      await checkPcGameRunning();
      if (!fs.existsSync(PC_GAME_EXE)) {
        return sendJson(res, 404, { ok: false, error: `Standalone executable not found at: ${PC_GAME_EXE}` });
      }
      if (pcGameState.running) {
        // If switching between PC Game and 3D Waiting Room, cleanly close previous window first
        if (pcGameState.activeScene && pcGameState.activeScene !== requestedScene && process.platform === 'win32') {
          await runExec('taskkill', ['/IM', 'RIFT_RobotInvasion.exe', '/F'], 4000);
          pcGameState.running = false;
          pcGameState.pid = null;
        } else {
          return sendJson(res, 200, { ok: true, alreadyRunning: true, message: `Standalone app (${pcGameState.activeScene || 'Arena_Main'}) is already running.`, pcGame: pcGameState });
        }
      }

      const spawnArgs = requestedScene === 'Arena_Main' ? [] : ['--scene', requestedScene];
      const child = spawn(PC_GAME_EXE, spawnArgs, {
        cwd: path.dirname(PC_GAME_EXE),
        detached: true,
        stdio: 'ignore'
      });
      child.unref();

      pcGameState.running = true;
      pcGameState.activeScene = requestedScene;
      pcGameState.pid = child.pid;
      pcGameState.startedAt = new Date().toISOString();
      broadcastState();

      const labelMap = {
        Arena_Main: 'RIFT: ROBOT INVASION (PC Single-Player Standalone)',
        VR_Lobby: 'RIFT 3D VR Waiting Room (No-VR Desktop Walkthrough)',
        VR_Arena_PvP: 'RIFT 3D VR Arena PvP (No-VR Spectator Preview)'
      };
      return sendJson(res, 200, {
        ok: true,
        message: `Launched ${labelMap[requestedScene]}.`,
        pcGame: pcGameState
      });
    }

    if (req.method === 'POST' && pathname === '/api/waiting-room/launch-3d') {
      await checkPcGameRunning();
      if (!fs.existsSync(PC_GAME_EXE)) {
        return sendJson(res, 404, { ok: false, error: `Standalone executable not found at: ${PC_GAME_EXE}` });
      }
      if (pcGameState.running && process.platform === 'win32') {
        await runExec('taskkill', ['/IM', 'RIFT_RobotInvasion.exe', '/F'], 4000);
      }
      const child = spawn(PC_GAME_EXE, ['--scene', 'VR_Lobby'], {
        cwd: path.dirname(PC_GAME_EXE),
        detached: true,
        stdio: 'ignore'
      });
      child.unref();
      pcGameState.running = true;
      pcGameState.activeScene = 'VR_Lobby';
      pcGameState.pid = child.pid;
      pcGameState.startedAt = new Date().toISOString();
      broadcastState();
      return sendJson(res, 200, {
        ok: true,
        message: 'Opened 3D VR Waiting Room in standalone desktop walkthrough mode (no VR headset needed)!',
        pcGame: pcGameState
      });
    }

    if (req.method === 'POST' && pathname === '/api/waiting-room/load-demo-squad') {
      const now = Date.now();
      const demos = [
        { deviceId: 'DEMO-Q3S-B1', name: 'Bay B1 (Demo Quest 3S)', currentPlayer: 'Vanguard-1', team: 'Blue', batteryPercent: 96 },
        { deviceId: 'DEMO-Q3S-B2', name: 'Bay B2 (Demo Quest 3S)', currentPlayer: 'Striker-2', team: 'Blue', batteryPercent: 89 },
        { deviceId: 'DEMO-Q3S-R1', name: 'Bay R1 (Demo Quest 3S)', currentPlayer: 'Reaper-1', team: 'Red', batteryPercent: 93 },
        { deviceId: 'DEMO-Q3S-R2', name: 'Bay R2 (Demo Quest 3S)', currentPlayer: 'Phantom-2', team: 'Red', batteryPercent: 84 }
      ];
      for (const d of demos) {
        let existing = headsets.find(h => h.deviceId === d.deviceId);
        if (!existing) {
          headsets.push({
            deviceId: d.deviceId,
            name: d.name,
            ipAddress: '127.0.0.1',
            online: true,
            batteryPercent: d.batteryPercent,
            appInstalled: true,
            appRunning: true,
            currentPlayer: d.currentPlayer,
            team: d.team,
            waitingRoomState: 'READY',
            currentMatchId: null,
            ready: true,
            lastSeenMs: now + 3600 * 1000, // Keep demo squad online for 1 hour without real VR headset
            identifyNonce: 0,
            isDemo: true
          });
        } else {
          existing.online = true;
          existing.waitingRoomState = 'READY';
          existing.lastSeenMs = now + 3600 * 1000;
        }
      }
      saveJson(HEADSETS_FILE, headsets);
      broadcastState();
      return sendJson(res, 200, { ok: true, message: 'Loaded 4 Demo VR Soldiers (2 Blue vs 2 Red) into Waiting Room — ready to test without VR hardware!' });
    }

    if (req.method === 'POST' && pathname === '/api/waiting-room/clear-demo-squad') {
      headsets = headsets.filter(h => !h.isDemo && !String(h.deviceId).startsWith('DEMO-'));
      saveJson(HEADSETS_FILE, headsets);
      broadcastState();
      return sendJson(res, 200, { ok: true, message: 'Cleared Demo VR Squad from Waiting Room.' });
    }

    if (req.method === 'POST' && pathname === '/api/pc-game/stop') {
      if (process.platform === 'win32') {
        await runExec('taskkill', ['/IM', 'RIFT_RobotInvasion.exe', '/F'], 4000);
      }
      pcGameState.running = false;
      pcGameState.activeScene = null;
      pcGameState.pid = null;
      broadcastState();
      return sendJson(res, 200, { ok: true, message: 'Stopped Standalone RIFT Window.', pcGame: pcGameState });
    }

    // --- USB DEBUGGING (ADB) TOOLS FOR META QUEST 3S HEADSETS & ANDROID TABLETS ---
    if (req.method === 'POST' && pathname === '/api/usb/scan') {
      const result = await scanUsbDevices();
      return sendJson(res, 200, result);
    }

    if (req.method === 'POST' && pathname === '/api/usb/install-apk') {
      const b = await readBody(req);
      const serial = String(b.serial || '').trim();
      const apk = b.apkPath ? path.resolve(ROOT, b.apkPath) : QUEST_APK_PATH;
      if (!serial) return sendJson(res, 400, { ok: false, error: 'USB device serial is required.' });
      if (!fs.existsSync(apk)) {
        return sendJson(res, 404, {
          ok: false,
          error: `Quest APK not found at ${apk}. Build RIFT_Quest3S.apk in Unity (Android target) first.`
        });
      }
      const adb = resolveAdbBinary();
      const r = await runExec(adb, ['-s', serial, 'install', '-r', apk], 120000);
      if (!r.ok) return sendJson(res, 200, { ok: false, message: `USB APK install failed: ${r.stderr || r.error}` });
      await scanUsbDevices();
      return sendJson(res, 200, { ok: true, message: `Installed RIFT APK on ${serial} via USB Debugging!`, output: r.stdout });
    }

    if (req.method === 'POST' && pathname === '/api/usb/launch-vr') {
      const b = await readBody(req);
      const serial = String(b.serial || '').trim();
      if (!serial) return sendJson(res, 400, { ok: false, error: 'USB device serial is required.' });
      const adb = resolveAdbBinary();
      const r = await runExec(adb, ['-s', serial, 'shell', 'monkey', '-p', config.questPackageName, '-c', 'android.intent.category.LAUNCHER', '1'], 8000);
      if (!r.ok) return sendJson(res, 200, { ok: false, message: `Failed to launch VR app on ${serial}: ${r.stderr || r.error}` });
      return sendJson(res, 200, { ok: true, message: `Launched RIFT VR Waiting Room on ${serial}!` });
    }

    if (req.method === 'POST' && pathname === '/api/usb/enable-wireless') {
      const b = await readBody(req);
      const serial = String(b.serial || '').trim();
      if (!serial) return sendJson(res, 400, { ok: false, error: 'USB device serial is required.' });
      const adb = resolveAdbBinary();
      const r = await runExec(adb, ['-s', serial, 'tcpip', '5555'], 8000);
      if (!r.ok) return sendJson(res, 200, { ok: false, message: `Wireless ADB setup failed: ${r.stderr || r.error}` });
      return sendJson(res, 200, { ok: true, message: `Wireless ADB (port 5555) enabled on ${serial}. You can now unplug USB and stay connected over Wi-Fi.` });
    }

    if (req.method === 'POST' && pathname === '/api/usb/open-tablet-dashboard') {
      const b = await readBody(req);
      const serial = String(b.serial || '').trim();
      if (!serial) return sendJson(res, 400, { ok: false, error: 'USB tablet serial is required.' });
      const adb = resolveAdbBinary();
      const url = `http://${getLocalLanIp()}:${PORT}`;
      const r = await runExec(adb, ['-s', serial, 'shell', 'am', 'start', '-a', 'android.intent.action.VIEW', '-d', url], 8000);
      if (!r.ok) return sendJson(res, 200, { ok: false, message: `Could not open dashboard on tablet ${serial}: ${r.stderr || r.error}` });
      return sendJson(res, 200, { ok: true, message: `Opened RIFT Operator Dashboard (${url}) on USB tablet ${serial}. Tap 'Add to Home Screen' on the tablet to install as an app!` });
    }

    // --- HEADSET REGISTRATION & WAITING ROOM MANAGEMENT ---
    if (req.method === 'POST' && pathname === '/api/headsets/register') {
      const b = await readBody(req);
      const deviceId = String(b.deviceId || '').trim();
      if (!deviceId) return sendJson(res, 400, { ok: false, error: 'deviceId is required' });

      let h = headsets.find(x => x.deviceId === deviceId);
      if (!h) {
        h = {
          deviceId,
          name: b.name || `Quest3S-Bay${headsets.length + 1}`,
          ipAddress: b.ipAddress || '',
          online: false,
          batteryPercent: -1,
          appInstalled: Boolean(b.appInstalled !== false),
          appRunning: false,
          currentPlayer: b.playerName || `Soldier_${headsets.length + 1}`,
          team: 'Unassigned',
          waitingRoomState: 'OFFLINE',
          currentMatchId: null,
          ready: false,
          lastSeenMs: 0,
          identifyNonce: 0,
          customNameLocked: Boolean(b.name),
          customPlayerLocked: Boolean(b.playerName)
        };
        headsets.push(h);
      } else {
        if (b.name) { h.name = b.name; h.customNameLocked = true; }
        if (b.ipAddress !== undefined) h.ipAddress = b.ipAddress;
        if (b.playerName) { h.currentPlayer = b.playerName; h.customPlayerLocked = true; }
      }
      saveJson(HEADSETS_FILE, headsets);
      broadcastState();
      return sendJson(res, 200, { ok: true, headset: h });
    }

    if (req.method === 'POST' && pathname === '/api/players/assign') {
      const b = await readBody(req);
      const h = headsets.find(x => x.deviceId === b.deviceId);
      if (!h) return sendJson(res, 404, { ok: false, error: 'Headset not found.' });
      if (currentMatch.status === 'ACTIVE' || currentMatch.status === 'COUNTDOWN') {
        return sendJson(res, 409, { ok: false, error: 'Cannot reassign teams while a VR match is running.' });
      }
      h.team = ['Blue', 'Red', 'Unassigned'].includes(b.team) ? b.team : 'Unassigned';
      if (b.playerName) { h.currentPlayer = String(b.playerName).trim(); h.customPlayerLocked = true; }
      saveJson(HEADSETS_FILE, headsets);
      broadcastState();
      return sendJson(res, 200, { ok: true, headset: h });
    }

    if (req.method === 'POST' && pathname === '/api/headsets/identify') {
      const b = await readBody(req);
      const h = headsets.find(x => x.deviceId === b.deviceId);
      if (!h) return sendJson(res, 404, { ok: false, error: 'Headset not found.' });
      h.identifyNonce = (h.identifyNonce || 0) + 1;
      saveJson(HEADSETS_FILE, headsets);
      broadcastState();
      return sendJson(res, 200, { ok: true, identifyNonce: h.identifyNonce });
    }

    if (req.method === 'POST' && pathname === '/api/headsets/remove') {
      const b = await readBody(req);
      headsets = headsets.filter(x => x.deviceId !== b.deviceId);
      saveJson(HEADSETS_FILE, headsets);
      broadcastState();
      return sendJson(res, 200, { ok: true });
    }

    if (req.method === 'POST' && pathname === '/api/headsets/remote-launch') {
      const b = await readBody(req);
      const h = headsets.find(x => x.deviceId === b.deviceId);
      if (!h) return sendJson(res, 404, { ok: false, error: 'Headset not found.' });
      if (!h.ipAddress) {
        return sendJson(res, 200, {
          ok: false,
          fallback: 'waiting_room',
          message: 'No LAN IP configured for this headset. Connect via USB Debugging tab to launch/enable wireless ADB, or keep RIFT Waiting Room open on the headset.'
        });
      }
      const adb = resolveAdbBinary();
      const target = h.ipAddress.includes(':') ? h.ipAddress : `${h.ipAddress}:5555`;
      const r = await runExec(adb, ['-s', target, 'shell', 'monkey', '-p', config.questPackageName, '-c', 'android.intent.category.LAUNCHER', '1'], 7000);
      if (!r.ok) {
        return sendJson(res, 200, {
          ok: false,
          fallback: 'waiting_room',
          message: `Wireless ADB launch unavailable (${r.error}). Use USB Debugging tab or keep headset in RIFT Waiting Room.`
        });
      }
      return sendJson(res, 200, { ok: true, message: `Launched RIFT VR on ${h.name} (${target}).` });
    }

    // --- VR-ONLY MULTIPLAYER MATCH LAUNCH & CONTROL ---
    if (req.method === 'POST' && pathname === '/api/match/launch') {
      const b = await readBody(req);
      const mode = ['TeamDeathmatch', 'TimedTeamBattle', 'PracticeMode'].includes(b.mode) ? b.mode : 'TimedTeamBattle';
      const arena = String(b.arena || 'VR_Arena_PvP');
      const durationMinutes = Math.max(1, Math.min(60, Number(b.durationMinutes || 5)));
      const maxPlayers = Math.max(2, Math.min(16, Number(b.maxPlayers || 8)));
      const teamSize = Math.max(1, Math.min(8, Number(b.teamSize || 4)));
      const playerHealth = Math.max(25, Math.min(500, Number(b.playerHealth || 100)));
      const respawnDelay = Math.max(1, Math.min(30, Number(b.respawnDelay || 5)));
      const scoreLimit = Math.max(1, Math.min(200, Number(b.scoreLimit || 25)));
      const friendlyFire = Boolean(b.friendlyFire);

      const bluePlayers = headsets.filter(h => h.team === 'Blue');
      const redPlayers = headsets.filter(h => h.team === 'Red');
      const assigned = [...bluePlayers, ...redPlayers];

      if (assigned.length === 0) {
        return sendJson(res, 400, { ok: false, error: 'VR Multiplayer requires at least 1 Quest headset assigned in the Waiting Room.' });
      }
      if (mode !== 'PracticeMode' && (bluePlayers.length === 0 || redPlayers.length === 0)) {
        return sendJson(res, 400, { ok: false, error: 'Team modes require at least 1 VR headset on Team A (Blue) AND 1 on Team B (Red).' });
      }
      if (bluePlayers.length > teamSize || redPlayers.length > teamSize) {
        return sendJson(res, 400, { ok: false, error: `Assigned headsets exceed configured team size (${teamSize} per team).` });
      }
      const offlineAssigned = assigned.filter(h => !h.online);
      if (offlineAssigned.length > 0 && !b.allowOfflineOverride) {
        return sendJson(res, 400, {
          ok: false,
          error: `Offline VR headset(s): ${offlineAssigned.map(x => x.name).join(', ')}. Ensure headsets are in the VR Waiting Room.`
        });
      }

      const matchId = generateMatchId();
      currentMatch = {
        matchId,
        platform: 'VR_ONLY',
        status: 'COUNTDOWN',
        mode,
        arena,
        durationMinutes,
        maxPlayers,
        teamSize,
        playerHealth,
        respawnDelay,
        scoreLimit,
        friendlyFire,
        teamAScore: 0,
        teamBScore: 0,
        remainingSeconds: durationMinutes * 60,
        winner: 'None',
        startedAt: new Date().toISOString(),
        endedAt: null,
        players: assigned.map(h => ({
          playerId: h.deviceId,
          deviceId: h.deviceId,
          displayName: h.currentPlayer,
          headsetName: h.name,
          team: h.team,
          connected: h.online,
          health: playerHealth,
          maxHealth: playerHealth,
          kills: 0,
          deaths: 0,
          score: 0
        }))
      };

      for (const h of assigned) {
        h.currentMatchId = matchId;
        h.waitingRoomState = 'IN_MATCH';
      }
      saveJson(HEADSETS_FILE, headsets);
      queueServerCommand('LAUNCH_MATCH', currentMatch);
      broadcastState();
      return sendJson(res, 200, { ok: true, match: currentMatch });
    }

    if (req.method === 'POST' && pathname === '/api/match/pause') {
      if (currentMatch.status !== 'ACTIVE' && currentMatch.status !== 'COUNTDOWN')
        return sendJson(res, 400, { ok: false, error: 'No active VR match to pause.' });
      currentMatch.status = 'PAUSED';
      queueServerCommand('PAUSE_MATCH', { matchId: currentMatch.matchId });
      broadcastState();
      return sendJson(res, 200, { ok: true, match: currentMatch });
    }

    if (req.method === 'POST' && pathname === '/api/match/resume') {
      if (currentMatch.status !== 'PAUSED')
        return sendJson(res, 400, { ok: false, error: 'VR match is not paused.' });
      currentMatch.status = 'ACTIVE';
      queueServerCommand('RESUME_MATCH', { matchId: currentMatch.matchId });
      broadcastState();
      return sendJson(res, 200, { ok: true, match: currentMatch });
    }

    if (req.method === 'POST' && pathname === '/api/match/end') {
      if (!currentMatch.matchId) return sendJson(res, 400, { ok: false, error: 'No VR match to end.' });
      currentMatch.status = 'ENDED';
      currentMatch.endedAt = new Date().toISOString();
      currentMatch.winner = currentMatch.teamAScore > currentMatch.teamBScore ? 'Team A (Blue)'
        : (currentMatch.teamBScore > currentMatch.teamAScore ? 'Team B (Red)' : 'Draw');
      saveMatchToHistory(Object.assign({}, currentMatch));
      for (const h of headsets) { h.currentMatchId = null; if (h.online) h.waitingRoomState = 'WAITING_ROOM'; }
      saveJson(HEADSETS_FILE, headsets);
      queueServerCommand('END_MATCH', { matchId: currentMatch.matchId });
      broadcastState();
      return sendJson(res, 200, { ok: true, match: currentMatch });
    }

    if (req.method === 'POST' && pathname === '/api/match/cancel') {
      if (currentMatch.matchId) {
        currentMatch.status = 'CANCELLED';
        currentMatch.endedAt = new Date().toISOString();
        for (const h of headsets) { h.currentMatchId = null; if (h.online) h.waitingRoomState = 'WAITING_ROOM'; }
        saveJson(HEADSETS_FILE, headsets);
        queueServerCommand('CANCEL_MATCH', { matchId: currentMatch.matchId });
      }
      broadcastState();
      return sendJson(res, 200, { ok: true, match: currentMatch });
    }

    if (req.method === 'POST' && pathname === '/api/match/reset') {
      for (const h of headsets) { h.currentMatchId = null; if (h.online) h.waitingRoomState = 'WAITING_ROOM'; }
      saveJson(HEADSETS_FILE, headsets);
      currentMatch = createEmptyMatch();
      queueServerCommand('RESET_MATCH', {});
      broadcastState();
      return sendJson(res, 200, { ok: true, match: currentMatch });
    }

    sendJson(res, 404, { ok: false, error: 'Endpoint not found' });
  } catch (err) {
    sendJson(res, 500, { ok: false, error: err.message });
  }
});

server.listen(PORT, '0.0.0.0', () => {
  const ip = getLocalLanIp();
  console.log('===================================================================');
  console.log('  RIFT: ROBOT INVASION - ARCADE OPERATOR COMMAND SERVER');
  console.log('===================================================================');
  console.log(`  PC Operator App:   http://localhost:${PORT}`);
  console.log(`  Tablet PWA App:    http://${ip}:${PORT}`);
  console.log(`  PC Game EXE:       ${PC_GAME_EXE} (${fs.existsSync(PC_GAME_EXE) ? 'READY' : 'MISSING'})`);
  console.log(`  Default PIN:       ${OPERATOR_PIN}`);
  console.log('===================================================================');
});
