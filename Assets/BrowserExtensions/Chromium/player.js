'use strict';

function startIslandMediaHandoff(publish) {
  const host = location.hostname;
  const youtube = host === 'www.youtube.com';
  const soundCloud = host === 'soundcloud.com' || host === 'www.soundcloud.com';
  const vkVideo = host === 'vkvideo.ru' || host === 'www.vkvideo.ru';
  const controlSelector = soundCloud ? '.playControls__play' : ({
    'open.spotify.com': '[data-testid="control-button-playpause"]',
    'music.youtube.com': 'ytmusic-player-bar #play-pause-button',
    'music.yandex.ru': '[class*="PlayerBar"] button',
    'music.yandex.com': '[class*="PlayerBar"] button',
    'music.vk.com': '[data-testid="music-player"] button, .audio_page_player button',
    'vk.com': '.audio_page_player button, .top_audio_player button',
    'vk.ru': '.audio_page_player button, .top_audio_player button',
  })[host];
  const now = () => performance.timeOrigin + performance.now();
  let gestureAt = 0;
  let startedAt = 0;
  let pausedByOtherAt = 0;
  let wasControlPlaying = false;
  let pauseRequestedControl = null;
  let announcedPlayer = null;

  function isYouTubePlayer(media) {
    if (!(media instanceof HTMLVideoElement) || !media.matches('video.html5-main-video')) return false;
    if (location.pathname.startsWith('/shorts/')) {
      return !!media.closest('ytd-reel-video-renderer[is-active], ytm-reel-video-renderer[is-active]');
    }
    return !!media.closest('#movie_player') && (
      (location.pathname === '/watch' && new URLSearchParams(location.search).has('v')) ||
      location.pathname.startsWith('/live/') ||
      !!document.querySelector('ytd-miniplayer[active]')
    );
  }

  function pausePlayers() {
    const control = playingControl();
    if (control) {
      if (control !== pauseRequestedControl) {
        pauseRequestedControl = control;
        control.click(); // Also pauses players that keep audio outside the DOM.
      }
      return;
    }
    const players = new Set(document.querySelectorAll(youtube ? 'video' : 'audio, video'));
    if (announcedPlayer) players.add(announcedPlayer);
    for (const media of players) {
      if (!media.paused && (!youtube || isYouTubePlayer(media))) media.pause();
    }
  }

  function playingControl() {
    if (soundCloud) return document.querySelector('.playControls__play.playing');
    if (!controlSelector) return null;
    return [...document.querySelectorAll(controlSelector)].find(control =>
      !control.closest('[hidden], [inert], [aria-hidden="true"]') &&
      /^(pause|пауза|приостановить)(?:$|[ :])/iu.test(
        (control.getAttribute('aria-label') || control.getAttribute('title') || '').trim()));
  }

  function started() {
    const at = now();
    const recentGesture = gestureAt > pausedByOtherAt && at - gestureAt < 5000;
    if (pausedByOtherAt && !recentGesture && at - pausedByOtherAt < 2000) {
      pausePlayers();
      return;
    }
    const watchPage = vkVideo && /^\/(?:video|clip)(?:-?\d|_ext\.php)/.test(location.pathname);
    if (!recentGesture && (document.visibilityState !== 'visible' || (!controlSelector && !youtube && !watchPage))) return;
    if (at - startedAt < 150) return;
    pausedByOtherAt = 0;
    startedAt = at;
    publish(at);
  }

  function recordGesture(event) {
    if (event.isTrusted && !event.repeat) gestureAt = now();
  }

  function checkControl() {
    const playing = !!playingControl();
    const justStarted = playing && !wasControlPlaying;
    wasControlPlaying = playing;
    if (!playing) pauseRequestedControl = null;
    if (justStarted) started();
  }

  document.addEventListener('pointerdown', recordGesture, true);
  document.addEventListener('keydown', event => {
    if ([' ', 'Enter', 'k', 'K', 'MediaPlayPause'].includes(event.key)) recordGesture(event);
  }, true);

  function onPlay(event) {
    const media = event.target;
    if (youtube ? !isYouTubePlayer(media) : !(media instanceof HTMLMediaElement)) return;
    if (media.paused || media.ended || (!youtube && (media.muted || media.volume === 0))) return;
    if (soundCloud && (wasControlPlaying || document.querySelector(controlSelector))) {
      checkControl();
      if (pausedByOtherAt && now() - pausedByOtherAt < 2000 && gestureAt <= pausedByOtherAt && !media.paused)
        media.pause();
      return;
    }
    if (announcedPlayer === media) return;
    announcedPlayer = media;
    started();
  }

  if (youtube || soundCloud) document.addEventListener('play', onPlay, true);
  document.addEventListener('playing', onPlay, true);
  document.addEventListener('volumechange', onPlay, true);
  function clearPlayer(event) {
    if (event.target === announcedPlayer) announcedPlayer = null;
  }
  document.addEventListener('pause', clearPlayer, true);
  document.addEventListener('ended', clearPlayer, true);

  if (controlSelector) {
    new MutationObserver(records => {
      if (records.some(record => record.type === 'childList' ? [...record.addedNodes, ...record.removedNodes]
        .some(node => node instanceof Element && (node.matches(controlSelector) || node.querySelector(controlSelector)))
        : record.target.matches(controlSelector))) checkControl();
    }).observe(document, { subtree: true, childList: true, attributes: true,
      attributeFilter: soundCloud ? ['class'] : ['aria-label', 'title'] });
    checkControl();
  }

  return at => {
    if (!Number.isFinite(at) || at <= Math.max(startedAt, pausedByOtherAt)) return;
    pausedByOtherAt = at;
    pausePlayers();
  };
}

// Report playback transitions, not every timeupdate. Retry only while actually blocked.
(() => {
  if (globalThis.__islandBufferSignals) return;
  globalThis.__islandBufferSignals = true;
  const runtime = (globalThis.browser ?? globalThis.chrome)?.runtime;
  if (!runtime) return;
  let active, token, retry, phase, position = 0, lastAt = 0;
  let serial = 0;
  const documentToken = Math.random().toString(36).slice(2);
  function report(media, state) {
    clearTimeout(retry);
    phase = state;
    if (Number.isFinite(media.currentTime)) position = media.currentTime;
    if (state === 'waiting') retry = setTimeout(() => {
      if (media !== active) return;
      if (media.ended || !media.isConnected) relinquish();
      else if (media.paused) report(media, 'paused');
      else report(media, !media.seeking && media.currentTime > position + .03 &&
        media.readyState >= 3 ? 'playing' : 'waiting');
    }, 10000);
    const metadata = navigator.mediaSession?.metadata;
    const title = String(metadata?.title || document.title.replace(/ [-|·] (?:YouTube(?: Music)?|Spotify|SoundCloud)$/i, '')).slice(0, 400);
    const observedAt = lastAt = Math.max(lastAt + 1, Date.now());
    try {
      runtime.sendMessage({ islandBuffer: { state, title, position, token, observedAt,
        artist: String(metadata?.artist ?? '').slice(0, 400),
        duration: Number.isFinite(media.duration) ? media.duration : 0 } })?.catch?.(()=>{});
    } catch {}
  }
  function relinquish() {
    if (active) report(active, 'release');
    active = token = phase = undefined;
    position = 0;
  }
  function handle({type, target: m}) {
    if (!(m instanceof HTMLMediaElement)) return;
    if (active && active !== m && (active.paused || active.ended || !active.isConnected)) relinquish();
    if (active && active !== m) return;
    if (type === 'playing' || type === 'waiting' || type === 'stalled' || type === 'seeking') {
      if (m.muted || m.paused || m.ended || !m.isConnected || type === 'stalled' && m.readyState >= 3) return;
      if (!active) {
        active = m;
        token = documentToken + '-' + ++serial;
      }
      const state = type === 'playing' && !m.seeking ? 'playing' : 'waiting';
      if (state !== phase || state === 'waiting' && Math.abs(m.currentTime - position) > .05) report(m, state);
    } else if (active === m) {
      if (type === 'timeupdate' || type === 'seeked') {
        if (phase === 'waiting' && !m.paused && !m.seeking && m.readyState >= 3 &&
            (type === 'seeked' || m.currentTime > position + .03)) report(m, 'playing');
        else if (type === 'seeked' && m.paused) report(m, 'paused');
      } else if (type === 'pause') report(m, 'paused');
      else if (type !== 'volumechange' || m.muted) relinquish();
    }
  }
  for (const type of ['waiting','stalled','seeking','seeked','playing','timeupdate','pause','ended','emptied','error','volumechange'])
    document.addEventListener(type, handle, true);
  addEventListener('pagehide', relinquish);
})();
