'use strict';

(() => {
  const TOKEN_KEY = 'rift_operator_token_v3';
  const PREFS_KEY = 'rift_operator_display_prefs_v1';

  let token = sessionStorage.getItem(TOKEN_KEY) || '';
  let sse = null;
  let state = null;
  let deferredInstallPrompt = null;

  const $ = id => document.getElementById(id);

  // ================= LIVE DISPLAY / GAMING MODE / FONT / COLOR / BRIGHTNESS =================
  const defaultPrefs = {
    theme: 'gaming-cyber',
    accent: 'amber',
    brightness: 105,
    font: 'gaming',
    scale: 'normal',
    fx: 'on'
  };

  let prefs = Object.assign({}, defaultPrefs);
  try {
    const saved = JSON.parse(localStorage.getItem(PREFS_KEY) || '{}');
    prefs = Object.assign({}, defaultPrefs, saved);
  } catch {}

  function applyDisplayPrefs() {
    const root = document.documentElement;
    root.setAttribute('data-theme', prefs.theme);
    root.setAttribute('data-accent', prefs.accent);
    root.setAttribute('data-font', prefs.font);
    root.setAttribute('data-scale', prefs.scale);
    root.setAttribute('data-fx', prefs.fx);
    root.style.setProperty('--brightness', String((Number(prefs.brightness) || 100) / 100));

    document.querySelectorAll('[data-theme-set]').forEach(b => b.classList.toggle('active', b.dataset.themeSet === prefs.theme));
    document.querySelectorAll('[data-accent-set]').forEach(b => b.classList.toggle('active', b.dataset.accentSet === prefs.accent));

    if ($('brightness-slider')) $('brightness-slider').value = String(prefs.brightness);
    if ($('brightness-readout')) $('brightness-readout').textContent = `${prefs.brightness}%`;
    if ($('font-family-select')) $('font-family-select').value = prefs.font;
    if ($('font-scale-select')) $('font-scale-select').value = prefs.scale;
    if ($('btn-toggle-fx')) {
      $('btn-toggle-fx').classList.toggle('active', prefs.fx === 'on');
      $('btn-toggle-fx').textContent = prefs.fx === 'on' ? 'HUD GLOW: ON' : 'HUD GLOW: OFF';
    }

    try { localStorage.setItem(PREFS_KEY, JSON.stringify(prefs)); } catch {}
  }

  applyDisplayPrefs();

  // ================= PWA REGISTRATION =================
  if ('serviceWorker' in navigator) {
    navigator.serviceWorker.register('/sw.js').catch(() => {});
  }

  window.addEventListener('beforeinstallprompt', e => {
    e.preventDefault();
    deferredInstallPrompt = e;
    const btn = $('btn-install-pwa');
    if (btn) btn.classList.remove('hidden');
  });

  // ================= TOASTS & API =================
  function toast(msg, type = 'info') {
    const box = $('toast-container');
    if (!box) return;
    const el = document.createElement('div');
    el.className = `toast ${type}`;
    el.textContent = msg;
    box.appendChild(el);
    setTimeout(() => el.remove(), 4800);
  }

  async function api(method, url, body) {
    const opts = { method, headers: { 'Content-Type': 'application/json' } };
    if (token) opts.headers['Authorization'] = `Bearer ${token}`;
    if (body !== undefined) opts.body = JSON.stringify(body);

    const res = await fetch(url, opts);
    const data = await res.json().catch(() => ({ ok: false, error: `HTTP ${res.status}` }));
    if (res.status === 401 && url !== '/api/auth/login') {
      logout();
      throw new Error('Session expired. Please unlock again.');
    }
    if (!res.ok) throw new Error(data.error || data.message || `Request failed (${res.status})`);
    return data;
  }

  function esc(str) {
    return String(str == null ? '' : str)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
  }

  function formatTime(sec) {
    const s = Math.max(0, Math.floor(Number(sec) || 0));
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  }

  // ================= AUTH & TABS =================
  function switchTab(tabId) {
    document.querySelectorAll('.nav-btn').forEach(b => b.classList.toggle('active', b.dataset.tab === tabId));
    document.querySelectorAll('.tab-panel').forEach(p => p.classList.toggle('active', p.id === `tab-${tabId}`));
  }

  function showApp() {
    $('login-screen').classList.add('hidden');
    $('app-shell').classList.remove('hidden');
    connectSSE();
    refreshState();
  }

  function logout() {
    token = '';
    sessionStorage.removeItem(TOKEN_KEY);
    if (sse) { sse.close(); sse = null; }
    $('app-shell').classList.add('hidden');
    $('login-screen').classList.remove('hidden');
    $('pin-input').value = '';
  }

  function connectSSE() {
    if (sse) sse.close();
    const chip = $('hdr-sse-chip');
    const txt = $('hdr-sse-text');
    sse = new EventSource(`/api/events?token=${encodeURIComponent(token)}`);
    sse.onopen = () => { chip.classList.add('ok'); chip.classList.remove('err'); txt.textContent = 'LIVE SYNC'; };
    sse.onmessage = ev => { try { state = JSON.parse(ev.data); renderAll(); } catch {} };
    sse.onerror = () => { chip.classList.remove('ok'); chip.classList.add('err'); txt.textContent = 'RECONNECTING'; };
  }

  async function refreshState() {
    try {
      const res = await api('GET', '/api/state');
      state = res.state;
      renderAll();
    } catch (e) { toast(e.message, 'err'); }
  }

  // ================= RENDERERS =================
  function renderAll() {
    if (!state) return;
    renderHeaderAndHome();
    renderWaitingRoom();
    renderMatchControl();
    renderUsbAndHeadsets();
    renderLiveMonitor();
    renderHistory();
  }

  function renderHeaderAndHome() {
    const info = state.serverInfo || {};
    const pc = state.pcGame || {};
    const hs = state.headsets || [];
    const usb = state.usbDevices || [];
    const m = state.currentMatch || {};

    const onlineVr = hs.filter(h => h.online).length;
    const blueCnt = hs.filter(h => h.team === 'Blue').length;
    const redCnt = hs.filter(h => h.team === 'Red').length;

    const sceneLabel = pc.activeScene === 'VR_Lobby' ? '3D WAITING ROOM'
      : (pc.activeScene === 'VR_Arena_PvP' ? '3D VR ARENA' : 'PC GAME');

    $('hdr-pc-text').textContent = pc.running ? `LIVE: ${sceneLabel}` : 'READY';
    $('hdr-vr-text').textContent = m.status || 'IDLE';
    $('hdr-tablet-url').textContent = info.dashboardUrl || window.location.origin;

    $('nav-wr-count').textContent = String(hs.length);
    $('nav-usb-count').textContent = String(usb.length);

    $('home-online-vr').textContent = String(onlineVr);
    $('home-team-a').textContent = String(blueCnt);
    $('home-team-b').textContent = String(redCnt);
    $('home-matches-count').textContent = String(state.historyCount || 0);

    const pcBadge = $('pc-state-badge');
    pcBadge.textContent = pc.running ? `RUNNING (${sceneLabel})` : (pc.exeExists ? 'READY' : 'EXE MISSING');
    pcBadge.className = `state-badge ${pc.running ? 'live' : (pc.exeExists ? '' : 'warn')}`;
    $('pc-exe-status').textContent = pc.exeExists ? 'RIFT_RobotInvasion.exe (Updated)' : 'Missing Windows Build';
    $('pc-pid-value').textContent = pc.running ? `${sceneLabel} • PID ${pc.pid || '—'}` : 'Stopped';
    $('btn-launch-pc').disabled = !pc.exeExists;
    $('btn-stop-pc').disabled = !pc.running;

    const vrBadge = $('vr-state-badge');
    vrBadge.textContent = m.status || 'IDLE';
    vrBadge.className = `state-badge ${(m.status === 'ACTIVE' || m.status === 'COUNTDOWN') ? 'live' : (m.status === 'PAUSED' ? 'warn' : '')}`;
    $('vr-wr-summary').textContent = `${onlineVr} Online • Blue ${blueCnt} vs Red ${redCnt}`;
    $('vr-match-id').textContent = m.matchId || 'No Active Match';
    $('vr-server-endpoint').textContent = `${info.matchServerHost || '127.0.0.1'}:${info.matchServerPort || 7777}`;

    $('infra-tablet-url').textContent = info.dashboardUrl || window.location.origin;
    $('infra-adb-status').textContent = info.adbDetected ? `Detected (${info.adbPath})` : 'Not Installed (Add Unity Android Module / Platform Tools)';
    $('infra-apk-status').textContent = info.questApkExists ? 'READY (RIFT_Quest3S.apk)' : 'Not Built Yet (Android Target in Unity)';
  }

  function renderWaitingRoom() {
    const hs = state.headsets || [];
    const m = state.currentMatch || {};
    const blue = hs.filter(h => h.team === 'Blue');
    const red = hs.filter(h => h.team === 'Red');
    const unassigned = hs.filter(h => h.team !== 'Blue' && h.team !== 'Red');

    $('wr-blue-count').textContent = `${blue.length} / 4`;
    $('wr-red-count').textContent = `${red.length} / 4`;
    $('wr-unassigned-count').textContent = String(unassigned.length);
    $('wr-match-status').textContent = m.status === 'IDLE' ? 'WAITING ROOM OPEN' : `MATCH ${m.status}`;
    $('wr-ready-summary').textContent = `${hs.filter(h => h.online).length} Online • ${blue.length} Blue vs ${red.length} Red`;

    const buildBayHtml = (team, list) => {
      const slots = Math.max(4, list.length);
      let html = '';
      for (let i = 0; i < slots; i++) {
        const h = list[i];
        const bayCode = team === 'Blue' ? `BAY B${i + 1}` : `BAY R${i + 1}`;
        if (!h) {
          html += `<div class="bay-slot empty"><span class="bay-id">${bayCode}</span><span>Empty Staging Pad</span></div>`;
          continue;
        }
        const cls = team === 'Blue' ? 'blue-filled' : 'red-filled';
        const bat = h.batteryPercent >= 0 ? `${h.batteryPercent}%` : '—';
        html += `
          <div class="bay-slot ${cls}">
            <div class="bay-top">
              <span class="bay-id">${bayCode} • ${esc(h.name)}</span>
              <span class="mini-badge ${h.online ? 'ok' : ''}">${esc(h.waitingRoomState || (h.online ? 'READY' : 'OFFLINE'))}</span>
            </div>
            <div class="bay-player">${esc(h.currentPlayer || 'Soldier')}</div>
            <div class="bay-meta">
              <span>Avatar: Infantry Soldier (${team})</span>
              <span>Battery: ${bat}</span>
            </div>
            <div class="bay-actions">
              <button class="btn btn-sm ${team === 'Blue' ? 'btn-red' : 'btn-blue'}" data-action="assign" data-id="${esc(h.deviceId)}" data-team="${team === 'Blue' ? 'Red' : 'Blue'}">MOVE ${team === 'Blue' ? 'RED' : 'BLUE'}</button>
              <button class="btn btn-sm btn-outline" data-action="identify" data-id="${esc(h.deviceId)}">IDENTIFY</button>
              <button class="btn btn-sm btn-ghost" data-action="rename" data-id="${esc(h.deviceId)}" data-team="${team}" data-player="${esc(h.currentPlayer)}">RENAME</button>
              <button class="btn btn-sm btn-ghost" data-action="assign" data-id="${esc(h.deviceId)}" data-team="Unassigned">UNASSIGN</button>
            </div>
          </div>`;
      }
      return html;
    };

    $('wr-blue-bays').innerHTML = buildBayHtml('Blue', blue);
    $('wr-red-bays').innerHTML = buildBayHtml('Red', red);

    if (unassigned.length === 0) {
      $('wr-unassigned-list').innerHTML = '<div class="empty-state">No unassigned headsets. Click <strong>LOAD DEMO SQUAD (NO VR TEST)</strong> above or open the <strong>3D WAITING ROOM</strong> anytime without a headset!</div>';
    } else {
      $('wr-unassigned-list').innerHTML = unassigned.map(h => `
        <div class="bay-slot">
          <div class="bay-top">
            <span class="bay-id">${esc(h.name)}</span>
            <span class="mini-badge ${h.online ? 'ok' : ''}">${h.online ? 'ONLINE' : 'OFFLINE'}</span>
          </div>
          <div class="bay-player">${esc(h.currentPlayer)}</div>
          <div class="bay-meta"><span>ID: ${esc(h.deviceId)}</span><span>Battery: ${h.batteryPercent >= 0 ? h.batteryPercent + '%' : '—'}</span></div>
          <div class="bay-actions">
            <button class="btn btn-sm btn-blue" data-action="assign" data-id="${esc(h.deviceId)}" data-team="Blue">ASSIGN BLUE</button>
            <button class="btn btn-sm btn-red" data-action="assign" data-id="${esc(h.deviceId)}" data-team="Red">ASSIGN RED</button>
            <button class="btn btn-sm btn-outline" data-action="identify" data-id="${esc(h.deviceId)}">IDENTIFY</button>
          </div>
        </div>`).join('');
    }
  }

  function renderMatchControl() {
    const m = state.currentMatch || {};
    const hs = state.headsets || [];
    $('mc-status').textContent = m.status || 'IDLE';
    $('mc-id').textContent = m.matchId || '—';
    $('mc-blue').textContent = String(hs.filter(h => h.team === 'Blue').length);
    $('mc-red').textContent = String(hs.filter(h => h.team === 'Red').length);
    $('mc-timer').textContent = formatTime(m.remainingSeconds);

    const isRunning = m.status === 'ACTIVE' || m.status === 'COUNTDOWN';
    $('btn-pause-match').disabled = !isRunning;
    $('btn-resume-match').disabled = m.status !== 'PAUSED';
    $('btn-end-match').disabled = !m.matchId || m.status === 'IDLE' || m.status === 'ENDED';
    $('btn-cancel-match').disabled = !m.matchId || m.status === 'IDLE';
  }

  function renderUsbAndHeadsets() {
    const info = state.serverInfo || {};
    const usb = state.usbDevices || [];
    const hs = state.headsets || [];

    const adbBadge = $('usb-adb-badge');
    adbBadge.textContent = info.adbDetected ? 'ADB: READY' : 'ADB: NOT FOUND';
    adbBadge.className = `mini-badge ${info.adbDetected ? 'ok' : 'warn'}`;

    const apkBadge = $('usb-apk-badge');
    apkBadge.textContent = info.questApkExists ? 'QUEST APK: READY' : 'QUEST APK: NOT BUILT';
    apkBadge.className = `mini-badge ${info.questApkExists ? 'ok' : 'warn'}`;

    const usbGrid = $('usb-devices-grid');
    if (usb.length === 0) {
      usbGrid.innerHTML = `<div class="empty-state">No USB Debugging devices detected yet. Connect a Quest 3S headset or Android tablet via USB-C and click <strong>SCAN USB DEVICES</strong>.</div>`;
    } else {
      usbGrid.innerHTML = usb.map(d => {
        const isVr = d.deviceType === 'VR_HEADSET';
        const bat = d.batteryPercent >= 0 ? `${d.batteryPercent}%` : '—';
        return `
          <div class="device-card ${isVr ? 'usb-vr' : 'usb-tablet'} ${d.state === 'device' ? 'online' : ''}">
            <div class="dev-top">
              <div><div class="dev-title">${esc(d.model)}</div><div class="dev-sub mono">Serial: ${esc(d.serial)}</div></div>
              <span class="mini-badge ${d.state === 'device' ? 'ok' : 'warn'}">${isVr ? 'QUEST VR' : 'TABLET'} • ${esc(d.state.toUpperCase())}</span>
            </div>
            <div class="dev-stats"><span>Battery: ${bat}</span><span>Wi-Fi IP: ${esc(d.wifiIp || 'Unknown')}</span></div>
            <div class="dev-actions">
              ${isVr ? `
                <button class="btn btn-sm btn-primary" data-usb="install-apk" data-serial="${esc(d.serial)}">INSTALL VR APK</button>
                <button class="btn btn-sm btn-cyan" data-usb="launch-vr" data-serial="${esc(d.serial)}">LAUNCH VR APP</button>
                <button class="btn btn-sm btn-outline" data-usb="wireless" data-serial="${esc(d.serial)}">WIRELESS ADB</button>
                <button class="btn btn-sm btn-blue" data-usb="register-vr" data-serial="${esc(d.serial)}" data-model="${esc(d.model)}" data-ip="${esc(d.wifiIp || '')}">ADD TO WAITING ROOM</button>
              ` : `
                <button class="btn btn-sm btn-primary" data-usb="open-tablet" data-serial="${esc(d.serial)}">OPEN OPERATOR APP ON TABLET</button>
                <button class="btn btn-sm btn-outline" data-usb="wireless" data-serial="${esc(d.serial)}">WIRELESS ADB</button>
              `}
            </div>
          </div>`;
      }).join('');
    }

    const hsGrid = $('headsets-grid');
    if (hs.length === 0) {
      hsGrid.innerHTML = '<div class="empty-state">No VR headsets registered yet. Register a headset above or click <strong>LOAD DEMO SQUAD</strong> in the Waiting Room tab.</div>';
    } else {
      hsGrid.innerHTML = hs.map(h => `
        <div class="device-card ${h.online ? 'online' : ''}">
          <div class="dev-top">
            <div><div class="dev-title">${esc(h.name)}</div><div class="dev-sub mono">${esc(h.deviceId)} • ${esc(h.ipAddress || 'No IP')}</div></div>
            <span class="mini-badge ${h.online ? 'ok' : ''}">${h.online ? 'ONLINE' : 'OFFLINE'}</span>
          </div>
          <div class="dev-stats"><span>Player: <strong>${esc(h.currentPlayer)}</strong></span><span>Team: <strong>${esc(h.team)}</strong></span><span>Battery: ${h.batteryPercent >= 0 ? h.batteryPercent + '%' : '—'}</span></div>
          <div class="dev-actions">
            <button class="btn btn-sm btn-blue" data-action="assign" data-id="${esc(h.deviceId)}" data-team="Blue">BLUE</button>
            <button class="btn btn-sm btn-red" data-action="assign" data-id="${esc(h.deviceId)}" data-team="Red">RED</button>
            <button class="btn btn-sm btn-outline" data-action="identify" data-id="${esc(h.deviceId)}">IDENTIFY</button>
            <button class="btn btn-sm btn-cyan" data-action="remote-launch" data-id="${esc(h.deviceId)}">REMOTE LAUNCH</button>
            <button class="btn btn-sm btn-ghost" data-action="delete" data-id="${esc(h.deviceId)}">DELETE</button>
          </div>
        </div>`).join('');
    }
  }

  function renderLiveMonitor() {
    const m = state.currentMatch || {};
    $('mon-score-a').textContent = String(m.teamAScore || 0);
    $('mon-score-b').textContent = String(m.teamBScore || 0);
    $('mon-mode').textContent = String(m.mode || 'TIMED TEAM BATTLE').toUpperCase();
    $('mon-clock').textContent = formatTime(m.remainingSeconds);
    $('mon-status').textContent = m.status || 'IDLE';

    const wb = $('mon-winner-banner');
    if (m.status === 'ENDED' && m.winner && m.winner !== 'None') {
      wb.textContent = `MATCH COMPLETE — WINNER: ${m.winner.toUpperCase()} (${m.teamAScore} - ${m.teamBScore})`;
      wb.classList.remove('hidden');
    } else wb.classList.add('hidden');

    const players = Array.isArray(m.players) ? m.players : [];
    const renderRows = team => {
      const list = players.filter(p => p.team === team);
      if (list.length === 0) return '<tr><td colspan="6" class="muted">No VR players in this squad.</td></tr>';
      return list.map(p => `<tr><td><strong>${esc(p.displayName)}</strong></td><td class="mono">${esc(p.headsetName || p.deviceId)}</td><td>${p.health ?? 0}/${p.maxHealth ?? 100}</td><td>${p.kills ?? 0}</td><td>${p.deaths ?? 0}</td><td><strong>${p.score ?? 0}</strong></td></tr>`).join('');
    };
    $('mon-blue-rows').innerHTML = renderRows('Blue');
    $('mon-red-rows').innerHTML = renderRows('Red');
  }

  function renderHistory() {
    const hist = state.recentHistory || [];
    const body = $('history-rows');
    if (hist.length === 0) {
      body.innerHTML = '<tr><td colspan="8" class="muted">No completed VR matches recorded yet.</td></tr>';
      return;
    }
    body.innerHTML = hist.map(m => `<tr><td class="mono">${esc(m.matchId)}</td><td>${esc(m.endedAt ? new Date(m.endedAt).toLocaleString() : '—')}</td><td>${esc(m.mode)}</td><td>${esc(m.arena)}</td><td class="txt-blue"><strong>${m.teamAScore ?? 0}</strong></td><td class="txt-red"><strong>${m.teamBScore ?? 0}</strong></td><td><strong>${esc(m.winner || '—')}</strong></td><td>${Array.isArray(m.players) ? m.players.length : 0}</td></tr>`).join('');
  }

  // ================= DISPLAY STUDIO EVENTS =================
  const toggleStudio = () => $('display-studio').classList.toggle('hidden');
  $('btn-toggle-display-studio').addEventListener('click', toggleStudio);
  $('btn-home-open-studio').addEventListener('click', toggleStudio);

  document.querySelectorAll('[data-theme-set]').forEach(btn => {
    btn.addEventListener('click', () => { prefs.theme = btn.dataset.themeSet; applyDisplayPrefs(); });
  });
  document.querySelectorAll('[data-accent-set]').forEach(btn => {
    btn.addEventListener('click', () => { prefs.accent = btn.dataset.accentSet; applyDisplayPrefs(); });
  });
  $('brightness-slider').addEventListener('input', e => {
    prefs.brightness = Number(e.target.value);
    applyDisplayPrefs();
  });
  $('btn-brightness-reset').addEventListener('click', () => {
    prefs.brightness = 105;
    applyDisplayPrefs();
  });
  $('font-family-select').addEventListener('change', e => { prefs.font = e.target.value; applyDisplayPrefs(); });
  $('font-scale-select').addEventListener('change', e => { prefs.scale = e.target.value; applyDisplayPrefs(); });
  $('btn-toggle-fx').addEventListener('click', () => { prefs.fx = prefs.fx === 'on' ? 'off' : 'on'; applyDisplayPrefs(); });

  // ================= CORE APP EVENTS =================
  $('login-form').addEventListener('submit', async e => {
    e.preventDefault();
    $('login-error').classList.add('hidden');
    try {
      const res = await api('POST', '/api/auth/login', { pin: $('pin-input').value.trim() });
      token = res.token;
      sessionStorage.setItem(TOKEN_KEY, token);
      showApp();
    } catch (err) {
      $('login-error').textContent = err.message;
      $('login-error').classList.remove('hidden');
    }
  });

  $('btn-logout').addEventListener('click', logout);
  $('btn-install-pwa').addEventListener('click', async () => {
    if (!deferredInstallPrompt) return;
    deferredInstallPrompt.prompt();
    await deferredInstallPrompt.userChoice;
    deferredInstallPrompt = null;
    $('btn-install-pwa').classList.add('hidden');
  });

  $('btn-copy-tablet-url').addEventListener('click', async () => {
    const url = $('hdr-tablet-url').textContent;
    try { await navigator.clipboard.writeText(url); toast(`Copied Tablet URL: ${url}`, 'ok'); }
    catch { toast(`Tablet URL: ${url}`, 'info'); }
  });

  document.querySelectorAll('.nav-btn').forEach(btn => btn.addEventListener('click', () => switchTab(btn.dataset.tab)));

  async function launchStandaloneScene(scene) {
    try {
      const r = await api('POST', '/api/pc-game/launch', { scene });
      toast(r.message, 'ok');
    } catch (err) { toast(err.message, 'err'); }
  }

  $('btn-launch-pc').addEventListener('click', () => launchStandaloneScene('Arena_Main'));
  $('btn-home-open-3d-wr').addEventListener('click', () => launchStandaloneScene('VR_Lobby'));
  $('btn-wr-open-3d').addEventListener('click', () => launchStandaloneScene('VR_Lobby'));
  $('btn-home-open-3d-arena').addEventListener('click', () => launchStandaloneScene('VR_Arena_PvP'));

  $('btn-stop-pc').addEventListener('click', async () => {
    try { const r = await api('POST', '/api/pc-game/stop'); toast(r.message, 'warn'); }
    catch (err) { toast(err.message, 'err'); }
  });

  $('btn-wr-load-demo').addEventListener('click', async () => {
    try { const r = await api('POST', '/api/waiting-room/load-demo-squad'); toast(r.message, 'ok'); }
    catch (err) { toast(err.message, 'err'); }
  });

  $('btn-wr-clear-demo').addEventListener('click', async () => {
    try { const r = await api('POST', '/api/waiting-room/clear-demo-squad'); toast(r.message, 'warn'); }
    catch (err) { toast(err.message, 'err'); }
  });

  async function launchMatch(overrides = {}) {
    const payload = Object.assign({
      mode: $('cfg-mode').value,
      arena: $('cfg-arena').value,
      durationMinutes: Number($('cfg-duration').value || 5),
      scoreLimit: Number($('cfg-score-limit').value || 25),
      teamSize: Number($('cfg-team-size').value || 4),
      maxPlayers: Number($('cfg-max-players').value || 8),
      playerHealth: Number($('cfg-health').value || 100),
      respawnDelay: Number($('cfg-respawn').value || 5),
      friendlyFire: $('cfg-friendly-fire').checked,
      allowOfflineOverride: $('cfg-offline-override').checked
    }, overrides);
    const res = await api('POST', '/api/match/launch', payload);
    toast(`VR Multiplayer Match ${res.match.matchId} launched!`, 'ok');
    switchTab('monitor');
  }

  $('btn-wr-quick-launch').addEventListener('click', async () => {
    try { await launchMatch(); } catch (err) { toast(err.message, 'err'); }
  });

  $('match-config-form').addEventListener('submit', async e => {
    e.preventDefault();
    try { await launchMatch(); } catch (err) { toast(err.message, 'err'); }
  });

  const bindMatchBtn = (id, path, msg, type = 'info') => {
    const el = $(id);
    if (!el) return;
    el.addEventListener('click', async () => {
      try { await api('POST', path); toast(msg, type); }
      catch (err) { toast(err.message, 'err'); }
    });
  };
  bindMatchBtn('btn-pause-match', '/api/match/pause', 'VR Match paused.', 'warn');
  bindMatchBtn('btn-resume-match', '/api/match/resume', 'VR Match resumed.', 'ok');
  bindMatchBtn('btn-end-match', '/api/match/end', 'VR Match ended & saved.', 'ok');
  bindMatchBtn('btn-cancel-match', '/api/match/cancel', 'VR Match cancelled.', 'warn');
  bindMatchBtn('btn-reset-match', '/api/match/reset', 'Returned headsets to Waiting Room.', 'info');
  bindMatchBtn('mon-btn-pause', '/api/match/pause', 'VR Match paused.', 'warn');
  bindMatchBtn('mon-btn-resume', '/api/match/resume', 'VR Match resumed.', 'ok');
  bindMatchBtn('mon-btn-end', '/api/match/end', 'VR Match ended & saved.', 'ok');
  bindMatchBtn('mon-btn-reset', '/api/match/reset', 'Returned to Waiting Room.', 'info');

  document.addEventListener('click', async e => {
    const gotoBtn = e.target.closest('[data-goto]');
    if (gotoBtn) { switchTab(gotoBtn.dataset.goto); return; }

    const actBtn = e.target.closest('[data-action]');
    if (actBtn) {
      const action = actBtn.dataset.action;
      const deviceId = actBtn.dataset.id;
      try {
        if (action === 'assign') {
          await api('POST', '/api/players/assign', { deviceId, team: actBtn.dataset.team });
          toast(`Updated ${deviceId} -> ${actBtn.dataset.team}`, 'ok');
        } else if (action === 'rename') {
          const nextName = window.prompt('Enter Soldier Callsign:', actBtn.dataset.player || '');
          if (nextName && nextName.trim()) {
            await api('POST', '/api/players/assign', { deviceId, team: actBtn.dataset.team, playerName: nextName.trim() });
            toast(`Renamed soldier to ${nextName.trim()}`, 'ok');
          }
        } else if (action === 'identify') {
          await api('POST', '/api/headsets/identify', { deviceId });
          toast(`Identify Beacon flashed on ${deviceId}`, 'info');
        } else if (action === 'remote-launch') {
          const r = await api('POST', '/api/headsets/remote-launch', { deviceId });
          toast(r.message || 'Remote launch sent.', r.ok ? 'ok' : 'warn');
        } else if (action === 'delete') {
          if (window.confirm(`Remove headset ${deviceId}?`)) {
            await api('POST', '/api/headsets/remove', { deviceId });
            toast(`Removed ${deviceId}`, 'warn');
          }
        }
      } catch (err) { toast(err.message, 'err'); }
      return;
    }

    const usbBtn = e.target.closest('[data-usb]');
    if (usbBtn) {
      const op = usbBtn.dataset.usb;
      const serial = usbBtn.dataset.serial;
      try {
        if (op === 'install-apk') {
          toast(`Installing Quest VR APK to ${serial} over USB...`, 'info');
          const r = await api('POST', '/api/usb/install-apk', { serial });
          toast(r.message, r.ok ? 'ok' : 'err');
        } else if (op === 'launch-vr') {
          const r = await api('POST', '/api/usb/launch-vr', { serial });
          toast(r.message, r.ok ? 'ok' : 'err');
        } else if (op === 'wireless') {
          const r = await api('POST', '/api/usb/enable-wireless', { serial });
          toast(r.message, r.ok ? 'ok' : 'err');
        } else if (op === 'open-tablet') {
          const r = await api('POST', '/api/usb/open-tablet-dashboard', { serial });
          toast(r.message, r.ok ? 'ok' : 'err');
        } else if (op === 'register-vr') {
          await api('POST', '/api/headsets/register', { deviceId: serial, name: usbBtn.dataset.model || `Quest3S-${serial.slice(-4)}`, ipAddress: usbBtn.dataset.ip || '' });
          toast(`Registered ${serial} in Waiting Room!`, 'ok');
        }
      } catch (err) { toast(err.message, 'err'); }
    }
  });

  $('btn-scan-usb').addEventListener('click', async () => {
    const btn = $('btn-scan-usb');
    btn.disabled = true; btn.textContent = 'SCANNING USB...';
    try {
      const r = await api('POST', '/api/usb/scan');
      $('usb-status-line').textContent = r.ok ? `USB scan complete: ${r.devices.length} device(s) found.` : r.message;
      toast(r.ok ? `Found ${r.devices.length} USB device(s).` : r.message, r.ok ? 'ok' : 'warn');
    } catch (err) { toast(err.message, 'err'); }
    finally { btn.disabled = false; btn.textContent = 'SCAN USB DEVICES'; }
  });

  $('register-headset-form').addEventListener('submit', async e => {
    e.preventDefault();
    try {
      await api('POST', '/api/headsets/register', {
        deviceId: $('reg-id').value.trim(),
        name: $('reg-name').value.trim(),
        playerName: $('reg-player').value.trim(),
        ipAddress: $('reg-ip').value.trim()
      });
      toast('VR Headset registered in Waiting Room!', 'ok');
      $('register-headset-form').reset();
    } catch (err) { toast(err.message, 'err'); }
  });

  $('btn-export-csv').addEventListener('click', () => {
    const hist = (state && state.recentHistory) || [];
    if (hist.length === 0) { toast('No match history to export.', 'warn'); return; }
    const header = ['MatchID', 'EndedAt', 'Mode', 'Arena', 'TeamAScore', 'TeamBScore', 'Winner', 'PlayerCount'];
    const rows = hist.map(m => [m.matchId, m.endedAt || '', m.mode, m.arena, m.teamAScore ?? 0, m.teamBScore ?? 0, m.winner || '', Array.isArray(m.players) ? m.players.length : 0].map(v => `"${String(v).replace(/"/g, '""')}"`).join(','));
    const blob = new Blob([[header.join(','), ...rows].join('\n')], { type: 'text/csv;charset=utf-8;' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `rift_vr_match_history_${Date.now()}.csv`;
    a.click();
    toast('Exported match history CSV.', 'ok');
  });

  if (token) showApp();
})();
