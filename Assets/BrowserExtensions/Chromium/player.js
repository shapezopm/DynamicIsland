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
