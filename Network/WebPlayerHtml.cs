namespace SoundSync.Network;

public static class WebPlayerHtml
{
    public const string Page = """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no">
<title>SoundSync — Wi-Fi Speaker</title>
<style>
  :root {
    --bg: #090b10;
    --card: #121621;
    --ctrl: #1a2030;
    --border: #232a3e;
    --accent: #6366f1;
    --teal: #10b981;
    --danger: #f43f5e;
    --text: #f8fafc;
    --secondary: #94a3b8;
    --muted: #64748b;
  }
  * { box-sizing: border-box; -webkit-tap-highlight-color: transparent; }
  body {
    margin: 0;
    padding: 18px 16px 32px;
    background: radial-gradient(circle at top center, #141a2e 0%, #090b10 55%);
    background-color: var(--bg);
    color: var(--text);
    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif;
    display: flex;
    justify-content: center;
    min-height: 100vh;
  }
  .wrap { width: 100%; max-width: 460px; }
  .header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 16px; }
  .title-group { display: flex; align-items: center; gap: 10px; }
  .title { font-size: 22px; font-weight: 800; letter-spacing: -0.02em; }
  .pill-tag {
    font-size: 10px; font-weight: 800; letter-spacing: 0.06em; padding: 3px 8px;
    border-radius: 6px; background: #172033; color: var(--teal); border: 1px solid #23334f;
  }
  .badge {
    font-size: 10px; font-weight: 800; letter-spacing: 0.05em; padding: 5px 10px; border-radius: 999px;
    background: var(--card); color: var(--muted); border: 1px solid var(--border);
  }
  .badge.live { background: rgba(16,185,129,0.16); color: var(--teal); border-color: rgba(16,185,129,0.45); }
  .warn {
    display: none;
    background: rgba(244,63,94,0.14); border: 1px solid rgba(244,63,94,0.45);
    color: #fda4af; padding: 12px 14px; border-radius: 12px; font-size: 12px; margin-bottom: 14px; line-height: 1.45;
  }
  .card {
    background: var(--card); border: 1px solid var(--border);
    border-radius: 14px; padding: 16px; margin-bottom: 14px;
    box-shadow: 0 8px 24px rgba(0,0,0,0.32);
  }
  .cta {
    width: 100%; padding: 14px; border: none; border-radius: 11px;
    font-size: 15px; font-weight: 700; color: white;
    background: linear-gradient(135deg, #6366f1, #4f46e5);
    cursor: pointer; transition: opacity 0.15s, transform 0.1s;
  }
  .cta:active { transform: scale(0.99); opacity: 0.88; }
  .cta.stop { background: linear-gradient(135deg, #f43f5e, #e11d48); }
  .status { margin-top: 10px; font-size: 12px; color: var(--secondary); text-align: center; }
  .meter-track { margin-top: 12px; height: 7px; background: #1b2133; border-radius: 999px; overflow: hidden; }
  .meter-fill { height: 100%; width: 0%; background: linear-gradient(90deg, #10b981, #34d399 65%, #f59e0b 88%, #f43f5e); }

  /* Media Player Bar */
  .media-row { display: grid; grid-template-columns: 1fr 1.3fr 1fr; gap: 10px; margin-top: 8px; }
  .media-btn {
    padding: 12px 10px; border-radius: 11px; border: 1px solid var(--border);
    background: var(--ctrl); color: var(--text); font-size: 14px; font-weight: 700;
    cursor: pointer; display: flex; align-items: center; justify-content: center; gap: 6px;
    transition: background 0.15s, transform 0.1s;
  }
  .media-btn.play { background: #1f2842; border-color: #364570; }
  .media-btn:active { transform: scale(0.96); background: #26314f; }

  .row-label {
    display: flex; justify-content: space-between; align-items: center;
    margin-bottom: 8px; font-size: 10.5px; font-weight: 700; letter-spacing: 0.06em;
    color: var(--muted); text-transform: uppercase;
  }
  .row-val { color: var(--text); font-size: 12px; letter-spacing: 0; text-transform: none; font-weight: 700; }
  .row-val.teal { color: var(--teal); }
  .ctrl-row { display: flex; align-items: center; gap: 10px; margin-bottom: 16px; }
  .ctrl-row:last-child { margin-bottom: 0; }

  /* Sleek Custom Sliders matching Desktop App */
  input[type="range"] {
    -webkit-appearance: none;
    appearance: none;
    flex: 1;
    height: 6px;
    border-radius: 999px;
    background: #22293d;
    outline: none;
  }
  input[type="range"]::-webkit-slider-thumb {
    -webkit-appearance: none;
    appearance: none;
    width: 18px;
    height: 18px;
    border-radius: 50%;
    background: #f8fafc;
    border: 2.5px solid #6366f1;
    box-shadow: 0 0 10px rgba(99,102,241,0.55);
    cursor: pointer;
  }
  input[type="range"]::-moz-range-thumb {
    width: 18px;
    height: 18px;
    border-radius: 50%;
    background: #f8fafc;
    border: 2.5px solid #6366f1;
    box-shadow: 0 0 10px rgba(99,102,241,0.55);
    cursor: pointer;
  }

  input[type="text"] {
    width: 100%; padding: 10px 12px; border-radius: 10px; border: 1px solid var(--border);
    background: #0d1018; color: var(--text); font-size: 13.5px; margin-bottom: 12px; outline: none;
  }
  input[type="text"]:focus { border-color: var(--accent); }

  .mini-btn {
    padding: 8px 12px; border-radius: 9px; border: 1px solid var(--border);
    background: var(--ctrl); color: var(--text); font-size: 12px; font-weight: 700;
    cursor: pointer; min-width: 48px;
  }
  .mini-btn.muted { background: var(--danger); border-color: var(--danger); }

  .presets { display: flex; flex-wrap: wrap; gap: 7px; margin-bottom: 16px; }
  .preset-btn {
    flex: 1 1 auto; padding: 7px 10px; border-radius: 8px;
    border: 1px solid var(--border); background: var(--ctrl); color: var(--secondary);
    font-size: 11.5px; font-weight: 700; cursor: pointer; text-align: center;
  }
  .preset-btn.active { background: var(--accent); border-color: var(--accent); color: white; }

  select {
    width: 100%; padding: 10px 12px; border-radius: 10px; border: 1px solid var(--border);
    background: var(--ctrl); color: var(--text); font-size: 13.5px; font-weight: 600; outline: none;
  }
</style>
</head>
<body>
<div class="wrap">
  <div class="header">
    <div class="title-group">
      <div class="title">SoundSync</div>
      <div class="pill-tag">WI-FI</div>
    </div>
    <div id="badge" class="badge">DISCONNECTED</div>
  </div>

  <div id="localWarn" class="warn">
    <b>Feedback Warning:</b> You opened this link on the same PC running SoundSync. Open it on a <b>phone, tablet, or second PC</b> instead to avoid feedback loops.
  </div>

  <div class="card">
    <div class="row-label"><span>Speaker Name</span></div>
    <input id="nameInput" type="text" placeholder="e.g. Rear Left Speaker">
    <button id="connectBtn" class="cta">Connect &amp; Play</button>
    <div class="meter-track"><div id="meterFill" class="meter-fill"></div></div>
    <div id="statusText" class="status">Pair your Bluetooth speaker to this device, then tap Connect &amp; Play.</div>
  </div>

  <div class="card">
    <div class="row-label"><span>PC Media Player Remote</span></div>
    <div class="media-row">
      <button id="prevBtn" class="media-btn">&#9198; Prev</button>
      <button id="playPauseBtn" class="media-btn play">&#9199; Play / Pause</button>
      <button id="nextBtn" class="media-btn">Next &#9197;</button>
    </div>
  </div>

  <div class="card">
    <div class="row-label"><span>Volume</span><span id="volVal" class="row-val">100%</span></div>
    <div class="ctrl-row">
      <input id="volSlider" type="range" min="0" max="150" value="100">
      <button id="muteBtn" class="mini-btn">Mute</button>
    </div>

    <div class="row-label"><span>Sync Delay</span><span id="delayVal" class="row-val teal">0 ms</span></div>
    <div class="ctrl-row">
      <button id="delayMinus" class="mini-btn">-5</button>
      <input id="delaySlider" type="range" min="0" max="500" value="0">
      <button id="delayPlus" class="mini-btn">+5</button>
    </div>

    <div class="row-label"><span>Channel / Pseudo-Surround</span></div>
    <select id="channelSelect">
      <option value="stereo">Stereo (L + R)</option>
      <option value="mono">Mono (Center)</option>
      <option value="left">Left Channel</option>
      <option value="right">Right Channel</option>
      <option value="surround">Surround (L - R)</option>
      <option value="subwoofer">Subwoofer (&lt;120 Hz)</option>
    </select>
  </div>

  <div class="card">
    <div class="row-label"><span>Tuning &amp; EQ Presets</span></div>
    <div class="presets">
      <button class="preset-btn" data-preset="flat">Flat</button>
      <button class="preset-btn" data-preset="bass">Bass Boost</button>
      <button class="preset-btn" data-preset="surround">Surround</button>
      <button class="preset-btn" data-preset="vocals">Vocals</button>
      <button class="preset-btn" data-preset="party">Party</button>
    </div>

    <div class="row-label"><span>Bass (100 Hz)</span><span id="bassVal" class="row-val">0 dB</span></div>
    <div class="ctrl-row"><input id="bassSlider" type="range" min="-12" max="12" step="1" value="0"></div>

    <div class="row-label"><span>Mid (1 kHz)</span><span id="midVal" class="row-val">0 dB</span></div>
    <div class="ctrl-row"><input id="midSlider" type="range" min="-12" max="12" step="1" value="0"></div>

    <div class="row-label"><span>Treble (8 kHz)</span><span id="trebleVal" class="row-val">0 dB</span></div>
    <div class="ctrl-row"><input id="trebleSlider" type="range" min="-12" max="12" step="1" value="0"></div>
  </div>
</div>

<script>
(() => {
  if (location.hostname === 'localhost' || location.hostname === '127.0.0.1') {
    document.getElementById('localWarn').style.display = 'block';
  }

  const PRESETS = {
    flat:     { bassDb: 0,  midDb: 0,  trebleDb: 0 },
    bass:     { bassDb: 7,  midDb: 0,  trebleDb: 2 },
    surround: { bassDb: 5,  midDb: -1, trebleDb: 5 },
    vocals:   { bassDb: -2, midDb: 5,  trebleDb: 3 },
    party:    { bassDb: 6,  midDb: -1, trebleDb: 6 }
  };

  const RING_CAP = 48000 * 3;
  const ringL = new Float32Array(RING_CAP);
  const ringR = new Float32Array(RING_CAP);
  let writeIdx = 0;
  let readPos = 0;
  let smoothedErrorMs = 0;
  let srcSampleRate = 48000;
  let isPrimed = false;
  let fadeEnv = 0;

  let ws = null;
  let audioCtx = null;
  let scriptNode = null;
  let bassFilter = null, midFilter = null, trebleFilter = null, subFilter = null;
  let gainNode = null;
  let isConnected = false;
  let wakeLock = null;
  let peakLevel = 0;

  const state = {
    name: '',
    volume: 1.0,
    muted: false,
    delayMs: 0,
    channelMode: 'stereo',
    bassDb: 0,
    midDb: 0,
    trebleDb: 0,
    preset: 'flat'
  };

  const nameInput = document.getElementById('nameInput');
  const connectBtn = document.getElementById('connectBtn');
  const badge = document.getElementById('badge');
  const statusText = document.getElementById('statusText');
  const meterFill = document.getElementById('meterFill');
  const volSlider = document.getElementById('volSlider');
  const volVal = document.getElementById('volVal');
  const muteBtn = document.getElementById('muteBtn');
  const delaySlider = document.getElementById('delaySlider');
  const delayVal = document.getElementById('delayVal');
  const delayMinus = document.getElementById('delayMinus');
  const delayPlus = document.getElementById('delayPlus');
  const channelSelect = document.getElementById('channelSelect');
  const bassSlider = document.getElementById('bassSlider');
  const bassVal = document.getElementById('bassVal');
  const midSlider = document.getElementById('midSlider');
  const midVal = document.getElementById('midVal');
  const trebleSlider = document.getElementById('trebleSlider');
  const trebleVal = document.getElementById('trebleVal');
  const presetBtns = Array.from(document.querySelectorAll('.preset-btn'));

  try {
    const saved = JSON.parse(localStorage.getItem('soundsync_client_v2') || '{}');
    Object.assign(state, saved);
  } catch {}

  function syncUiFromState() {
    nameInput.value = state.name || '';
    volSlider.value = Math.round(state.volume * 100);
    volVal.textContent = Math.round(state.volume * 100) + '%';
    muteBtn.textContent = state.muted ? 'Muted' : 'Mute';
    muteBtn.classList.toggle('muted', state.muted);
    delaySlider.value = state.delayMs;
    delayVal.textContent = state.delayMs + ' ms';
    channelSelect.value = state.channelMode;
    bassSlider.value = state.bassDb;
    bassVal.textContent = (state.bassDb > 0 ? '+' : '') + state.bassDb + ' dB';
    midSlider.value = state.midDb;
    midVal.textContent = (state.midDb > 0 ? '+' : '') + state.midDb + ' dB';
    trebleSlider.value = state.trebleDb;
    trebleVal.textContent = (state.trebleDb > 0 ? '+' : '') + state.trebleDb + ' dB';
    presetBtns.forEach(b => b.classList.toggle('active', b.dataset.preset === state.preset));
  }

  function setParamImmediate(param, val) {
    if (!param || !audioCtx) return;
    const now = audioCtx.currentTime;
    try { param.cancelScheduledValues(now); } catch {}
    param.setValueAtTime(val, now);
  }

  function applyAudioParams() {
    if (!audioCtx) return;
    setParamImmediate(gainNode && gainNode.gain, state.muted ? 0 : state.volume);
    setParamImmediate(bassFilter && bassFilter.gain, state.bassDb);
    setParamImmediate(midFilter && midFilter.gain, state.midDb);
    setParamImmediate(trebleFilter && trebleFilter.gain, state.trebleDb);
    setParamImmediate(subFilter && subFilter.frequency, state.channelMode === 'subwoofer' ? 120 : 22000);
  }

  function applyDelayImmediate() {
    if (!isPrimed) return;
    const targetLag = ((state.delayMs + 160) * srcSampleRate) / 1000;
    if (writeIdx >= targetLag) {
      readPos = writeIdx - targetLag;
      smoothedErrorMs = 0;
      fadeEnv = 0;
    }
  }

  function saveAndReport() {
    try { localStorage.setItem('soundsync_client_v2', JSON.stringify(state)); } catch {}
    if (ws && ws.readyState === WebSocket.OPEN) {
      ws.send(JSON.stringify(state));
    }
  }

  function sendMediaAction(action) {
    if (ws && ws.readyState === WebSocket.OPEN) {
      ws.send(JSON.stringify({ type: 'media', action }));
    } else {
      statusText.textContent = 'Connect first to control PC media playback.';
    }
  }

  function playPingChime() {
    if (!audioCtx) return;
    const now = audioCtx.currentTime;
    const osc = audioCtx.createOscillator();
    const g = audioCtx.createGain();
    osc.type = 'sine';
    osc.frequency.setValueAtTime(660, now);
    osc.frequency.setValueAtTime(880, now + 0.14);
    g.gain.setValueAtTime(0.35, now);
    g.gain.exponentialRampToValueAtTime(0.001, now + 0.45);
    osc.connect(g);
    g.connect(audioCtx.destination);
    osc.start(now);
    osc.stop(now + 0.46);
  }

  syncUiFromState();

  document.getElementById('prevBtn').addEventListener('click', () => sendMediaAction('prev'));
  document.getElementById('playPauseBtn').addEventListener('click', () => sendMediaAction('playpause'));
  document.getElementById('nextBtn').addEventListener('click', () => sendMediaAction('next'));

  presetBtns.forEach(btn => {
    btn.addEventListener('click', () => {
      const p = PRESETS[btn.dataset.preset];
      if (!p) return;
      state.preset = btn.dataset.preset;
      state.bassDb = p.bassDb;
      state.midDb = p.midDb;
      state.trebleDb = p.trebleDb;
      syncUiFromState();
      applyAudioParams();
      saveAndReport();
    });
  });

  nameInput.addEventListener('change', () => { state.name = nameInput.value.trim(); saveAndReport(); });
  volSlider.addEventListener('input', () => { state.volume = Number(volSlider.value) / 100; syncUiFromState(); applyAudioParams(); saveAndReport(); });
  muteBtn.addEventListener('click', () => { state.muted = !state.muted; syncUiFromState(); applyAudioParams(); saveAndReport(); });
  delaySlider.addEventListener('input', () => { state.delayMs = Math.max(0, Math.min(500, Number(delaySlider.value))); syncUiFromState(); applyDelayImmediate(); saveAndReport(); });
  delayMinus.addEventListener('click', () => { state.delayMs = Math.max(0, state.delayMs - 5); syncUiFromState(); applyDelayImmediate(); saveAndReport(); });
  delayPlus.addEventListener('click', () => { state.delayMs = Math.min(500, state.delayMs + 5); syncUiFromState(); applyDelayImmediate(); saveAndReport(); });
  channelSelect.addEventListener('change', () => { state.channelMode = channelSelect.value; applyAudioParams(); saveAndReport(); });
  bassSlider.addEventListener('input', () => { state.preset = 'custom'; state.bassDb = Number(bassSlider.value); syncUiFromState(); applyAudioParams(); saveAndReport(); });
  midSlider.addEventListener('input', () => { state.preset = 'custom'; state.midDb = Number(midSlider.value); syncUiFromState(); applyAudioParams(); saveAndReport(); });
  trebleSlider.addEventListener('input', () => { state.preset = 'custom'; state.trebleDb = Number(trebleSlider.value); syncUiFromState(); applyAudioParams(); saveAndReport(); });

  function disconnect() {
    isConnected = false;
    isPrimed = false;
    if (ws) { try { ws.close(); } catch {} ws = null; }
    if (scriptNode) { try { scriptNode.disconnect(); } catch {} scriptNode = null; }
    if (audioCtx) { try { audioCtx.close(); } catch {} audioCtx = null; }
    try { if (wakeLock) { wakeLock.release(); wakeLock = null; } } catch {}
    connectBtn.textContent = 'Connect & Play';
    connectBtn.classList.remove('stop');
    badge.textContent = 'DISCONNECTED';
    badge.classList.remove('live');
    meterFill.style.width = '0%';
    statusText.textContent = 'Disconnected.';
  }

  async function connect() {
    const AudioCtx = window.AudioContext || window.webkitAudioContext;
    audioCtx = new AudioCtx({ latencyHint: 'interactive' });
    await audioCtx.resume();

    writeIdx = 0; readPos = 0; smoothedErrorMs = 0; isPrimed = false; fadeEnv = 0;

    scriptNode = audioCtx.createScriptProcessor(1024, 0, 2);
    scriptNode.onaudioprocess = (e) => {
      const outL = e.outputBuffer.getChannelData(0);
      const outR = e.outputBuffer.getChannelData(1);
      const frames = outL.length;
      const outRate = audioCtx.sampleRate;

      const targetLag = ((state.delayMs + 160) * srcSampleRate) / 1000;
      let buffered = writeIdx - readPos;

      if (!isPrimed) {
        if (buffered >= targetLag) {
          isPrimed = true;
          fadeEnv = 0;
        } else {
          outL.fill(0); outR.fill(0);
          return;
        }
      }

      const errorMs = ((buffered - targetLag) * 1000) / srcSampleRate;
      if (Math.abs(errorMs) > 260 && buffered >= targetLag) {
        readPos = writeIdx - targetLag;
        smoothedErrorMs = 0;
        fadeEnv = 0;
      }

      smoothedErrorMs = smoothedErrorMs * 0.94 + errorMs * 0.06;

      let drift = 1.0;
      if (smoothedErrorMs > 2) drift = 1.0 + Math.min(0.005, (smoothedErrorMs - 2) * 0.00018);
      else if (smoothedErrorMs < -2) drift = 1.0 - Math.min(0.005, (-smoothedErrorMs - 2) * 0.00018);

      const step = (srcSampleRate / outRate) * drift;
      const mode = state.channelMode;
      let localPeak = 0;

      for (let i = 0; i < frames; i++) {
        if (readPos + 1 >= writeIdx) {
          isPrimed = false;
          fadeEnv = 0;
          for (let r = i; r < frames; r++) { outL[r] = 0; outR[r] = 0; }
          break;
        }

        const f0 = Math.floor(readPos);
        const frac = readPos - f0;
        const i0 = f0 % RING_CAP;
        const i1 = (f0 + 1) % RING_CAP;
        const l = ringL[i0] + (ringL[i1] - ringL[i0]) * frac;
        const r = ringR[i0] + (ringR[i1] - ringR[i0]) * frac;
        readPos += step;

        let sL, sR;
        if (mode === 'mono' || mode === 'subwoofer') { sL = sR = (l + r) * 0.5; }
        else if (mode === 'left') { sL = sR = l * 0.88 + r * 0.12; }
        else if (mode === 'right') { sL = sR = r * 0.88 + l * 0.12; }
        else if (mode === 'surround') { const d = (l - r) * 0.7071; sL = d; sR = d; }
        else { sL = l; sR = r; }

        if (fadeEnv < 1.0) fadeEnv = Math.min(1.0, fadeEnv + 0.002);
        sL *= fadeEnv;
        sR *= fadeEnv;
        outL[i] = sL;
        outR[i] = sR;

        const a = Math.max(Math.abs(sL), Math.abs(sR));
        if (a > localPeak) localPeak = a;
      }

      peakLevel = localPeak > peakLevel ? localPeak : peakLevel * 0.8 + localPeak * 0.2;
    };

    bassFilter = audioCtx.createBiquadFilter();
    bassFilter.type = 'lowshelf'; bassFilter.frequency.value = 100;

    midFilter = audioCtx.createBiquadFilter();
    midFilter.type = 'peaking'; midFilter.frequency.value = 1000; midFilter.Q.value = 1.0;

    trebleFilter = audioCtx.createBiquadFilter();
    trebleFilter.type = 'highshelf'; trebleFilter.frequency.value = 8000;

    subFilter = audioCtx.createBiquadFilter();
    subFilter.type = 'lowpass'; subFilter.frequency.value = 22000; subFilter.Q.value = 0.707;

    gainNode = audioCtx.createGain();
    applyAudioParams();

    scriptNode.connect(bassFilter);
    bassFilter.connect(midFilter);
    midFilter.connect(trebleFilter);
    trebleFilter.connect(subFilter);
    subFilter.connect(gainNode);
    gainNode.connect(audioCtx.destination);

    const proto = location.protocol === 'https:' ? 'wss:' : 'ws:';
    ws = new WebSocket(`${proto}//${location.host}/ws`);
    ws.binaryType = 'arraybuffer';
    statusText.textContent = 'Connecting to PC...';

    ws.onopen = () => {
      isConnected = true;
      connectBtn.textContent = 'Disconnect';
      connectBtn.classList.add('stop');
      badge.textContent = 'LIVE WI-FI';
      badge.classList.add('live');
      statusText.textContent = 'Connected — streaming live audio from PC.';
      saveAndReport();
      try { if ('wakeLock' in navigator) navigator.wakeLock.request('screen').then(w => wakeLock = w).catch(() => {}); } catch {}
    };

    ws.onmessage = (evt) => {
      if (typeof evt.data === 'string') {
        try {
          const msg = JSON.parse(evt.data);
          if (msg.type === 'ping') { playPingChime(); return; }
        } catch {}
        return;
      }

      if (!(evt.data instanceof ArrayBuffer) || evt.data.byteLength <= 8) return;
      const view = new DataView(evt.data);
      const sr = view.getUint32(0, true);
      if (sr >= 8000 && sr <= 192000) srcSampleRate = sr;

      const pcm = new Int16Array(evt.data, 8);
      const frames = pcm.length >> 1;
      const inv = 1 / 32768;

      for (let i = 0; i < frames; i++) {
        const idx = writeIdx % RING_CAP;
        ringL[idx] = pcm[i * 2] * inv;
        ringR[idx] = pcm[i * 2 + 1] * inv;
        writeIdx++;
      }

      if (writeIdx - readPos > RING_CAP - 4096) {
        readPos = writeIdx - ((state.delayMs + 160) * srcSampleRate) / 1000;
      }
    };

    ws.onclose = () => {
      if (isConnected) {
        disconnect();
        statusText.textContent = 'Disconnected from PC. Tap Connect & Play to reconnect.';
      }
    };
    ws.onerror = () => {
      statusText.textContent = 'Connection error — make sure you are on the same Wi-Fi network.';
    };
  }

  connectBtn.addEventListener('click', () => {
    if (isConnected || ws) disconnect();
    else connect();
  });

  setInterval(() => {
    if (!isConnected) return;
    peakLevel *= 0.85;
    meterFill.style.width = Math.min(100, Math.round(peakLevel * 115)) + '%';
  }, 50);
})();
</script>
</body>
</html>
""";
}
