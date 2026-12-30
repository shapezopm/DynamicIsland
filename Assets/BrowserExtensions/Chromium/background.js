'use strict';

const api = globalThis.browser ?? chrome;
const scripts = api.runtime.getManifest().content_scripts ?? [];
// Gecko may return resolved extension URLs where Chromium returns relative paths.
function matchesForScript(file) {
  const url = api.runtime.getURL(file);
  return scripts.find(entry => entry.js?.some(path => path === file || path === url || path === '/' + file))?.matches ?? [];
}

const handoffPatterns = matchesForScript('extension.js');
const handoffOrigins = new Set(handoffPatterns.map(pattern => new URL(pattern).origin));
const musicPatterns = matchesForScript('likes.js');
let latest = 0;

const webPatterns = ['http://*/*', 'https://*/*'];
const allSitesScript = 'island-media-all-sites';

const handoffFiles = ['player.js', 'extension.js'];
const attachHandoff = (tabId, allFrames = true) => api.scripting.executeScript({
  target: { tabId, allFrames }, files: handoffFiles,
});

async function configureHandoff(attachExisting) {
  const hasAccess = await api.permissions.contains({ origins: webPatterns });
  const [registered] = await api.scripting.getRegisteredContentScripts({ ids: [allSitesScript] });
  if (!hasAccess && registered) await api.scripting.unregisterContentScripts({ ids: [allSitesScript] });
  if (hasAccess && !registered) {
    await api.scripting.registerContentScripts([{
      id: allSitesScript, matches: webPatterns, excludeMatches: handoffPatterns,
      js: handoffFiles, allFrames: true, runAt: 'document_start',
    }]);
  }
  if (!attachExisting) return;
  const tabs = await api.tabs.query({ url: hasAccess ? webPatterns : handoffPatterns });
  await Promise.allSettled(tabs.filter(tab => tab.id != null && !tab.discarded).map(tab =>
    attachHandoff(tab.id).catch(() => attachHandoff(tab.id, false))));
}

let configuration = Promise.resolve();
function syncHandoff(attachExisting = true) {
  configuration = configuration.catch(() => {}).then(() => configureHandoff(attachExisting));
  return configuration;
}
api.runtime.onInstalled.addListener(() => { void syncHandoff().catch(() => {}); });
api.runtime.onStartup.addListener(() => { void syncHandoff().catch(() => {}); });
api.permissions.onRemoved.addListener(() => { void syncHandoff(false).catch(() => {}); });

async function pauseTab(tab, message) {
  const send = () => api.tabs.sendMessage(tab.id, { type: 'island-media-pause', at: message.at });
  try {
    await send();
  } catch {
    // Firefox invalidates content scripts when a temporary add-on is reloaded.
    // Retry an audible tab once and only while this request is still current.
    if (!tab.audible || message.at !== latest) return;
    await attachHandoff(tab.id).catch(() => attachHandoff(tab.id, false));
    if (message.at === latest && (await api.storage.local.get({ autoPause: true })).autoPause && message.at === latest)
      await send();
  }
}

async function handoff(message, sender) {
  const [{ autoPause }, allSites] = await Promise.all([
    api.storage.local.get({ autoPause: true }), api.permissions.contains({ origins: webPatterns }),
  ]);
  if (!autoPause || message.at <= latest) return;
  const origin = new URL(sender.url);
  if (!handoffOrigins.has(origin.origin) && !(allSites && ['http:', 'https:'].includes(origin.protocol))) return;

  latest = message.at;
  const tabs = await api.tabs.query({ url: allSites ? webPatterns : handoffPatterns });
  if (message.at !== latest || !(await api.storage.local.get({ autoPause: true })).autoPause
      || message.at !== latest) return;
  await Promise.allSettled(tabs
    .filter(tab => tab.incognito === sender.tab.incognito && tab.id != null && tab.id !== sender.tab.id && !tab.discarded)
    .map(tab => pauseTab(tab, message)));
}

api.runtime.onMessage.addListener((message, sender, respond) => {
  if (message?.type === 'island-handoff-configure' && !sender.tab) {
    syncHandoff().then(() => respond(true), () => respond(false));
    return true;
  }
  if (message?.type !== 'island-media-started' || !sender.url ||
      sender.tab?.id == null || !Number.isFinite(message.at) || message.at <= latest) return;
  handoff(message, sender).then(() => respond(), () => respond());
  return true;
});

const foldTabTitle = value => String(value ?? '').normalize('NFKC').toLowerCase()
  .replace(/[^\p{L}\p{N}]+/gu, ' ').trim();

async function findMediaTab(request) {
  const target = request.target;
  const generic = 'Browser media';
  if (target?.service === generic) {
    const tab = await api.tabs.get(target.tab).catch(() => null);
    if (!tab || tab.incognito || tab.discarded || !tab.url || tab.url !== target.key) return null;
    return { service: generic, key: tab.url, tab: tab.id, playing: !!tab.audible };
  }

  if (target) return findTrack(request);

  const title = foldTabTitle(request.title);
  if (!title) return null;
  const artist = foldTabTitle(request.artist);
  const allSites = await api.permissions.contains({ origins: webPatterns });
  const tabs = (await api.tabs.query({ url: allSites ? webPatterns : handoffPatterns }))
    .filter(tab => !tab.incognito && !tab.discarded && tab.id != null &&
      typeof tab.url === 'string' && tab.url.length <= 2048);
  const currentlyAudible = tabs.filter(tab => tab.audible);
  const playingCandidates = request.playing && currentlyAudible.length ? currentlyAudible : tabs;
  const candidate = tab => ({ service: generic, key: tab.url, tab: tab.id, playing: !!tab.audible });

  // Query verified player metadata first. The sidebar/tab title can be the
  // name of a playlist or page and may not reflect the track in the player.
  const verified = (await Promise.all(playingCandidates.map(async tab => {
    const read = () => api.tabs.sendMessage(tab.id, { type: 'island-media-identity' }, { frameId: 0 });
    let media = await read().catch(() => undefined);
    if (media === undefined) {
      try {
        await api.scripting.executeScript({ target: { tabId: tab.id }, files: ['player.js', 'extension.js'] });
        media = await read();
      } catch { return null; }
    }
    return foldTabTitle(media?.title) === title && (!artist || foldTabTitle(media?.artist) === artist) ? tab : null;
  }))).filter(Boolean);
  if (verified.length === 1) return candidate(verified[0]);
  if (verified.length > 1) return null;

  const track = await findTrack(request);
  if (track) return track;
  const exact = tabs.filter(tab => foldTabTitle(tab.title) === title);
  const corresponding = exact.length ? exact : tabs.filter(tab =>
    title.length >= 5 && (' ' + foldTabTitle(tab.title) + ' ').includes(' ' + title + ' '));
  const audible = corresponding.filter(tab => tab.audible);
  const pool = request.playing && audible.length ? audible : corresponding;
  return pool.length === 1 ? candidate(pool[0]) : null;
}

async function navigateMedia(request) {
  const track = await findMediaTab(request);
  if (request.action !== 'focus-tab') return track;
  if (!track) return request.target && { ...request.target, navigationError: 'tab-or-track-not-matched' };
  if (!request.target || track.tab !== request.target.tab || track.service !== request.target.service ||
      track.key !== request.target.key) return null;
  try {
    const tab = await api.tabs.update(track.tab, { active: true });
    if (!tab?.active) return { ...track, navigationError: 'tab-not-active' };
    await api.windows.update(tab.windowId, { focused: true }).catch(() => {});
    return { ...track, focused: true };
  } catch (error) {
    return { ...track, navigationError: String(error?.message ?? 'tab-update-failed').slice(0, 160) };
  }
}

const musicAlarm = 'dynamic-island-music-reconnect';
const hex = bytes => Array.from(new Uint8Array(bytes), byte => byte.toString(16).padStart(2, '0')).join('').toUpperCase();
let musicSocket;
let musicReady = false;
let opening = false;
let musicRetry;
let musicRetryDelay = 1000;

async function findTrack(request) {
  const ask = async tab => {
    const message = { type: 'island-music-like', request };
    try {
      const response = await api.tabs.sendMessage(tab, message, { frameId: 0 });
      if (response !== undefined || request.target) return response ?? null;
    } catch { if (request.target && request.action !== "focus-tab") return null; }
    // Installation and reloads can leave existing tabs without a reply, even if they
    // still have the unrelated playback listener. An unacknowledged write is never repeated.
    try {
      await api.scripting.executeScript({ target: { tabId: tab }, files: ['likes.js'] });
      return await api.tabs.sendMessage(tab, message, { frameId: 0 });
    } catch { return null; }
  };
  if (request.target) {
    const track = await ask(request.target.tab);
    return track && { ...track, tab: request.target.tab };
  }
  if (!musicPatterns.length) return null;
  const tabs = (await api.tabs.query({ url: musicPatterns }))
    .filter(tab => !tab.incognito && !tab.discarded && Number.isInteger(tab.id));
  const candidates = (await Promise.all(tabs.map(async tab => {
    const track = await ask(tab.id);
    return track && { ...track, tab: tab.id, playing: track.playing || tab.audible };
  }))).filter(Boolean);
  const playing = request.playing ? candidates.filter(track => track.playing) : [];
  const matchingPlayback = playing.length ? playing : candidates;
  const ready = matchingPlayback.filter(track => !track.blocked);
  const pool = ready.length ? ready : matchingPlayback;
  return pool.length === 1 ? pool[0] : null;
}

async function connectMusic() {
  if (opening || musicSocket || api.extension.inIncognitoContext) return;
  opening = true;
  try {
    const { musicCode } = await api.storage.local.get('musicCode');
    if (!/^[a-f0-9]{64}$/i.test(musicCode ?? '') || musicSocket) return;
    const nonce = hex(crypto.getRandomValues(new Uint8Array(32)));
    const key = await crypto.subtle.importKey('raw', new Uint8Array(musicCode.match(/../g).map(pair => parseInt(pair, 16))),
      { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    const sign = async (role, challenge) => hex(await crypto.subtle.sign('HMAC', key,
      new TextEncoder().encode(role + ':' + nonce + challenge)));
    const socket = musicSocket = new WebSocket('ws://127.0.0.1:47616/music/');
    let keepAlive;
    let verified = false;
    let downloadTimer, inspecting=false, repeat=false, lastList;
    // Gecko can reset startTime when resuming the same download id.
    const starts=new Map();
    const dl=api.extension?.inIncognitoContext ? null : api.downloads;
    const refresh=async()=>{
      if (!dl || !musicReady || musicSocket!==socket || socket.readyState!==WebSocket.OPEN) return;
      if(inspecting){repeat=true;return;}
      inspecting=true;
      clearTimeout(downloadTimer);
      try {
        // Gecko reports paused transfers as interrupted.
        const items=await dl.search({state:'in_progress'});
        if(globalThis.browser){
          const paused=await dl.search({state:'interrupted',paused:true});
          for(const d of paused) if(!items.some(item=>item.id===d.id)) items.push(d);
        }
        for(const d of items) if(!d.incognito && !starts.has(d.id) && d.startTime) starts.set(d.id,d.startTime);
        for(const id of starts.keys()) if(!items.some(d=>d.id===id)) starts.delete(id);
        const downloads=items.filter(d=>!d.incognito && d.filename && d.startTime).slice(0,40).map(d=>({
          id:d.id, started:starts.get(d.id), name:d.filename.split(/[\\/]/).pop().slice(0,255),
          received:d.bytesReceived,total:d.totalBytes,paused:d.paused
        }));
        const list=JSON.stringify({downloads});
        if(socket.readyState!==WebSocket.OPEN) return;
        if(list!==lastList) {socket.send(list);lastList=list;}
        if(items.some(d=>!d.incognito && !d.paused)) downloadTimer=setTimeout(refresh,800);
      } catch {} finally {inspecting=false;if(repeat){repeat=false;void refresh();}}
    };
    let completedFiles = false;
    const changed = delta => {
      clearTimeout(downloadTimer);
      downloadTimer = setTimeout(refresh, 100);
      if (!completedFiles || delta?.state?.current !== 'complete') return;
      void dl.search({id: delta.id}).then(([item]) => {
        if (item && item.state === 'complete' && item.exists !== false && !item.incognito && item.filename &&
            musicReady && musicSocket === socket && socket.readyState === WebSocket.OPEN)
          socket.send(JSON.stringify({completedFile: item.filename}));
      }).catch(() => {});
    };
    const handshake = setTimeout(() => socket.close(), 4500);
    socket.addEventListener('open', () => socket.send(nonce));
    socket.addEventListener('close', () => {
      clearInterval(keepAlive);
      clearTimeout(downloadTimer);
      dl?.onChanged.removeListener(changed);
      dl?.onCreated.removeListener(changed);
      dl?.onErased.removeListener(changed);
      clearTimeout(handshake);
      if (musicSocket === socket) {
        musicSocket = null;
        musicReady = false;
        clearTimeout(musicRetry);
        musicRetry = setTimeout(() => void connectMusic().catch(() => {}), musicRetryDelay);
        musicRetryDelay = Math.min(musicRetryDelay * 2, 20000);
      }
    });
    socket.addEventListener('message', async event => {
      try {
        if (musicSocket !== socket) return;
        const message = JSON.parse(event.data);
        if (!verified) {
          if (!/^[0-9A-F]{64}$/.test(message.challenge) || await sign('server', message.challenge) !== message.proof)
            return socket.close();
          verified = true;
          if (socket.readyState === WebSocket.OPEN) socket.send(await sign('client', message.challenge));
          return;
        }
        if (message.ready === true) {
          clearTimeout(handshake);
          musicReady = true;
          completedFiles = message.completedFiles === true;
          if(dl){
            dl.onCreated.addListener(changed);
            dl.onChanged.addListener(changed);
            dl.onErased.addListener(changed);
            void refresh();
          }
          musicRetryDelay = 1000;
          keepAlive ??= setInterval(() => {
            if (socket.readyState === WebSocket.OPEN) socket.send('ping');
          }, 20000);
          return;
        }
        if (musicReady && typeof message.completedFiles === 'boolean') {
          completedFiles = message.completedFiles;
          return;
        }
        if(musicReady && dl && message.action==='download'){
          const {downloadId:id,started,pause}=message;
          if(!Number.isInteger(id) || typeof pause!=='boolean') return;
          try {
            const [d]=await dl.search({id});
            if(d && !d.incognito && starts.get(id)===started && (d.state==='in_progress' || d.state==='interrupted' && d.paused) && d.paused!==pause)
              await (pause ? dl.pause(id) : dl.resume(id));
          } catch {} finally {void refresh();}
          return;
        }
        if (!musicReady || !/^[a-f0-9]{32}$/.test(message.id)) return;
        const navigation = message.action === 'find-tab' || message.action === 'focus-tab';
        const track = await (navigation ? navigateMedia({ ...message, liked: null }) : findTrack(message)).catch(() => null);
        if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ id: message.id, track }));
      } catch {
        socket.close();
      }
    });
  } finally { opening = false; }
}

function startMusic() {
  if (api.extension.inIncognitoContext) return;
  void api.storage.local.get('musicCode').then(({ musicCode }) => {
    if (!musicCode) return api.alarms.clear(musicAlarm);
    api.alarms.create(musicAlarm, { periodInMinutes: 0.5 });
    return connectMusic();
  }).catch(() => {});
}

api.alarms.onAlarm.addListener(alarm => {
  if (alarm.name === musicAlarm) void connectMusic().catch(() => {});
});
api.storage.onChanged.addListener((changes, area) => {
  if (area !== 'local' || !changes.musicCode) return;
  clearTimeout(musicRetry);
  musicRetryDelay = 1000;
  musicSocket?.close();
  musicSocket = null;
  musicReady = false;
  startMusic();
});
api.runtime.onStartup.addListener(startMusic);
api.runtime.onInstalled.addListener(startMusic);
api.runtime.onMessage.addListener((message, sender, respond) => {
  if (sender.url !== api.runtime.getURL('music.html') || message?.type !== 'island-music-status') return;
  void connectMusic().catch(() => {});
  respond(musicReady);
});
void connectMusic().catch(() => {});

const bufferTabs = new Map();
const bufferEngine = api.runtime.getURL('').startsWith('moz-extension:') ? 'gecko' : 'chromium';
function sendBuffer(signal) {
  if (!musicReady || musicSocket?.readyState !== WebSocket.OPEN) return false;
  try { musicSocket.send(JSON.stringify({bufferState: {...signal, engine:bufferEngine}})); return true; }
  catch { return false; }
}
api.runtime.onMessage.addListener((message, sender) => {
  const signal = message?.islandBuffer;
  const tab = sender.tab?.id;
  if (!signal || !Number.isInteger(tab) || tab < 0 || sender.tab.incognito) return;
  const frame = sender.frameId ?? 0;
  if (!sendBuffer({...signal, tab, frame})) return;
  let frames = bufferTabs.get(tab);
  if (signal.state === 'waiting' || signal.state === 'paused') {
    if (!frames) bufferTabs.set(tab, frames = new Map());
    frames.set(frame, signal.token);
  } else if (frames?.get(frame) === signal.token) {
    frames.delete(frame);
    if (!frames.size) bufferTabs.delete(tab);
  }
});
api.tabs.onRemoved.addListener(tab => {
  const frames = bufferTabs.get(tab);
  if (!frames) return;
  bufferTabs.delete(tab);
  for (const [frame, token] of frames)
    sendBuffer({state:'release', tab, frame, token, observedAt:Date.now()});
});
