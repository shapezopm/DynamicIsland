'use strict';

if (!globalThis.dynamicIslandLikeListener) {
  globalThis.dynamicIslandLikeListener = true;
  const api = globalThis.browser ?? chrome;
  const host = location.hostname;
  const service = ({
    'soundcloud.com': 'SoundCloud', 'www.soundcloud.com': 'SoundCloud',
    'music.youtube.com': 'YouTube Music', 'open.spotify.com': 'Spotify',
    'music.yandex.ru': 'Яндекс Музыка', 'music.yandex.com': 'Яндекс Музыка',
    'vk.com': 'VK Музыка', 'vk.ru': 'VK Музыка', 'music.vk.com': 'VK Музыка',
  })[host];
  const normalize = value => String(value ?? '').normalize('NFC').replace(/\s+/gu, ' ').trim().toLowerCase();
  const identity = value => normalize(String(value ?? '').normalize('NFKC')
    .replace(/[\u00ad\u061c\u200b\u200e\u200f\u202a-\u202e\u2060\u2066-\u2069\ufeff]/gu, '')
    .replace(/[‘’]/gu, "'").replace(/[“”]/gu, '"').replace(/[‐‑–—−]/gu, '-'));
  const label = element => normalize(element?.getAttribute('aria-label') ||
    element?.getAttribute('aria-labelledby')?.split(/\s+/).map(id => document.getElementById(id)?.textContent).join(' ') ||
    element?.getAttribute('title'));
  const name = element => element?.getAttribute('title') || element?.textContent?.trim() || '';
  const usable = element => element?.isConnected && !element.disabled &&
    element.getAttribute('aria-disabled') !== 'true' && !element.closest('[hidden], [inert], [aria-hidden="true"]');
  const pressed = element => {
    const value = element?.getAttribute('aria-pressed') ?? element?.getAttribute('aria-checked');
    return value === 'true' ? true : value === 'false' ? false : null;
  };
  const one = (scope, selector, filter = usable) => {
    const matches = [...(scope?.querySelectorAll(selector) ?? [])].filter(filter);
    return matches.length === 1 ? matches[0] : null;
  };
  const linkPath = el => {
    if (!el?.href) return '';
    const url = new URL(el.href, location.href);
    return url.protocol === 'https:' && (url.hostname === host ||
      (service === 'SoundCloud' && ['soundcloud.com', 'www.soundcloud.com'].includes(url.hostname)) ||
      (service === 'VK Музыка' && ['vk.com', 'vk.ru', 'music.vk.com'].includes(url.hostname)))
      ? url.pathname : '';
  };
  const button = (scope, labels) => one(scope, 'button, [role="button"]', item => usable(item) && labels.includes(label(item)));
  const artists = (scope, selector) => [...(scope?.querySelectorAll(selector) ?? [])].map(name).filter(Boolean);
  const isPause = element => /^(pause|пауза)(?:$|[ :])/.test(label(element));

  function soundCloud() {
    const bar = one(document, '.playbackSoundBadge');
    const title = one(bar, '.playbackSoundBadge__titleLink');
    const key = linkPath(title);
    const like = one(bar, 'button.playbackSoundBadge__like');
    if (!/^\/[^/]+\/[^/]+\/?$/.test(key)) return null;
    const action = label(like);
    const state = pressed(like) ?? (like?.classList.contains('sc-button-selected') ||
      /^(liked|unlike|убрать лайк)(?:$|[ :])/u.test(action) ? true :
      /^(like|нравится)(?:$|[ :])/u.test(action) ? false : null);
    const play = document.querySelector('.playControls__play');
    const blocked = !document.querySelector('.header__userNavUsernameButton') ? 'sign-in' :
      !like || state === null ? 'player-control' : null;
    return { key, title: title.textContent.trim(), alternateTitle: name(title).replace(/^current track:\s*/i, ''),
      artists: artists(bar, '.playbackSoundBadge__lightLink'), like, state,
      blocked, playing: !!play?.classList.contains('playing') || isPause(play) };
  }

  let youtubeIdentity = null;
  function youtube() {
    const bar = one(document, 'ytmusic-player-bar');
    const title = bar?.querySelector('.title');
    // The title link, when present, stays bound to the player when navigating other pages.
    const href = title?.closest('a[href]') ?? bar?.querySelector('a[href*="watch?v="]');
    const video = document.querySelector('#movie_player video');
    const trackTitle = title?.textContent?.trim() || name(title);
    if (!video?.currentSrc || !trackTitle) return null;
    const metadata = navigator.mediaSession?.metadata;
    const sameMetadata = identity(metadata?.title) === identity(trackTitle);
    const source = video.currentSrc;
    const pageKey = new URL(location.href).searchParams.get('v');
    const linkKey = href ? new URL(href.href).searchParams.get('v') : null;
    const artworkKey = (sameMetadata ? metadata.artwork : []).map(({src}) =>
      src.match(/^https:\/\/(?:i\.ytimg\.com|img\.youtube\.com)\/(?:vi|vi_webp)\/([\w-]{11})\//)?.[1]).find(Boolean);
    const savedKey = youtubeIdentity?.source === source && youtubeIdentity.title === identity(trackTitle)
      ? youtubeIdentity.key : null;
    const videoKey = linkKey ?? artworkKey ?? savedKey ?? pageKey;
    const id = /^[\w-]{11}$/.test(videoKey ?? '') ? videoKey : null;
    // Audio mode can omit both the video link and the video ID in Media Session artwork.
    // Keep a tab-local target tied to the mini-player title, artist and media source.
    if (!id && (!sameMetadata || !identity(metadata.artist))) return null;
    if (id) youtubeIdentity = { source, title: identity(trackTitle), key: id };
    const key = id ?? JSON.stringify(['ytmusic', identity(trackTitle), identity(metadata.artist), source]);
    const playerPage = document.querySelector('ytmusic-player-page');
    const rendererSelector = 'ytmusic-like-button-renderer, segmented-like-dislike-button-view-model';
    const scope = one(bar, 'ytmusic-like-button-renderer')
      ?? one(bar, 'segmented-like-dislike-button-view-model')
      ?? (id && pageKey === id ? one(playerPage, rendererSelector) : null) ?? bar;
    const like = one(scope, '#like-button button, button#like-button, tp-yt-paper-icon-button#like-button, like-button-view-model button')
      ?? button(scope, ['like', 'unlike', 'i like this', 'remove like', 'нравится', 'мне нравится',
        'убрать отметку "нравится"', 'убрать отметку «нравится»', 'убрать лайк']);
    const rating = scope?.getAttribute('like-status');
    const state = pressed(like) ?? (['LIKE', 'INDIFFERENT', 'DISLIKE'].includes(rating) ? rating === 'LIKE' : null);
    if (!like || state === null) return null;
    return { key, title: trackTitle, alternateTitle: name(title), artists: artists(bar, '.byline a'), like, state, media: video };
  }

  const spotifyAdd = ['add to liked songs', 'save to your liked songs', 'добавить в любимые треки', 'добавить в понравившиеся треки'];
  const spotifyRemove = ['remove from liked songs', 'удалить из любимых треков', 'удалить из понравившихся треков'];
  function spotify() {
    const bar = one(document, '[data-testid="now-playing-widget"]');
    const title = one(bar, 'a[data-testid="context-item-link"][href*="/track/"]') ?? one(bar, 'a[href^="/track/"]');
    const key = linkPath(title);
    const like = button(bar, [...spotifyAdd, ...spotifyRemove, 'add to playlist', 'добавить в плейлист'])
      ?? one(bar, 'button[data-testid="add-button"]');
    if (!/^\/track\/[A-Za-z0-9]{22}$/.test(key) || !like) return null;
    const action = label(like);
    const state = spotifyAdd.includes(action) ? false : spotifyRemove.includes(action) ? true : null;
    if (state === null && pressed(like) !== true) return null;
    return { key, title: name(title), artists: artists(bar, 'a[href^="/artist/"]'), like, state,
      playing: isPause(document.querySelector('[data-testid="now-playing-bar"] [data-testid="control-button-playpause"]')) };
  }

  function yandex() {
    const bar = one(document, '[class*="PlayerBarDesktop_root"]')
      ?? one(document, '[aria-label="Плеер"], [aria-label="Player"]')
      ?? one(document, '[class*="PlayerBar_root"]');
    const title = one(bar, 'a[data-test-id][href*="/track/"]') ?? one(bar, 'a[href*="/track/"]');
    const key = linkPath(title).match(/\/track\/(\d+)\/?$/)?.[1];
    const like = button(bar, ['нравится', 'мне нравится', 'убрать из понравившихся', 'убрать лайк', 'like', 'unlike'])
      ?? one(bar, 'button[class*="LikeButton_root"]');
    const state = pressed(like);
    if (!key || !like || state === null) return null;
    return { key, title: name(title), artists: artists(bar, 'a[href^="/artist/"]'), like, state,
      playing: !![...bar.querySelectorAll('button')].find(isPause) };
  }

  const vkAdd = ['добавить в мою музыку', 'добавить в музыку', 'добавить в аудиозаписи',
    'добавить в мои аудиозаписи', 'add to my music'];
  const vkRemove = ['удалить из моей музыки', 'убрать из моей музыки', 'удалить из музыки',
    'убрать из музыки', 'удалить из аудиозаписей', 'удалить из моих аудиозаписей', 'remove from my music'];
  const vkActions = [...vkAdd, ...vkRemove];
  const vkAudioKey = element => linkPath(element).match(/^\/audio(-?\d+_\d+)\/?$/)?.[1];
  const vkState = control => vkRemove.includes(label(control)) ? true :
    vkAdd.includes(label(control)) ? false : pressed(control);

  function vkModernPlayer() {
    const players = new Map();
    const controls = 'button, [role="button"], [aria-label][tabindex]';
    const previousLabels = ['предыдущая аудиозапись', 'предыдущий трек', 'previous track'];
    const nextLabels = ['следующая аудиозапись', 'следующий трек', 'next track'];
    const titles = 'a[href^="/audio"], a[href*="/audio-"]';
    for (const like of document.querySelectorAll(controls)) {
      if (!usable(like) || !vkActions.includes(label(like))) continue;
      if (like.closest('[role="listitem"], [data-audio]')) continue;
      let scope = like.parentElement, title = null, credits = [];
      for (let depth = 0; scope && depth < 9; depth++, scope = scope.parentElement) {
        const links = [...scope.querySelectorAll(titles)].filter(item => usable(item) && vkAudioKey(item));
        const sessionTitle = identity(navigator.mediaSession?.metadata?.title);
        const matchingLinks = sessionTitle ? links.filter(link => identity(link.textContent) === sessionTitle ||
          identity(name(link)) === sessionTitle) : links;
        const keys = new Set(matchingLinks.map(vkAudioKey));
        if (!title && keys.size > 1) break;
        if (!title && matchingLinks.length) {
          title = matchingLinks[0];
          credits = artists(scope, 'a[href*="/artist/"]');
        }
        if (!title) continue;
        const buttons = [...scope.querySelectorAll(controls)].filter(usable);
        const navigation = buttons.map(label);
        if (!navigation.some(value => previousLabels.includes(value)) ||
          !navigation.some(value => nextLabels.includes(value))) continue;
        const key = vkAudioKey(title);
        const track = { key, title: title.textContent.trim() || name(title),
          artists: credits, like, state: vkState(like),
          playing: buttons.some(item => isPause(item) || label(item) === 'приостановить') };
        const previous = players.get(key);
        if (!previous) players.set(key, track);
        else if (previous.state !== track.state) return null;
        break;
      }
    }
    return players.size === 1 ? players.values().next().value : null;
  }

  function vk() {
    const modern = vkModernPlayer();
    if (modern) return modern;
    const bar = one(document, '.audio_page_player, .top_audio_player, [data-testid="audio-player"], [data-testid="music-player"]');
    const title = one(bar, '[data-testid="track-title"], .audio_page_player__track_name, .audio_player__title, .audio_player__title_link')
      ?? one(bar, 'a[href^="/audio"]');
    const audio = title?.closest('[data-audio]')?.getAttribute('data-audio');
    let dataId;
    if (audio) {
      try {
        const [id, owner] = JSON.parse(audio);
        if (/^-?\d+$/.test(owner) && /^\d+$/.test(id)) dataId = owner + '_' + id;
      } catch { }
    }
    const key = title?.closest('[data-full-id]')?.getAttribute('data-full-id')
      ?? title?.closest('[data-audio-id]')?.getAttribute('data-audio-id')
      ?? dataId ?? (title?.href ?? title?.querySelector('a')?.href)?.match(/(?:\/audio|[?&]z=audio)(-?\d+_\d+)/)?.[1];
    const like = button(bar, vkActions)
      ?? one(bar, '.audio_page_player__add, .audio_player__add, .top_audio_player__add');
    const action = label(like);
    const state = vkState(like) ?? (/^(удалить из|remove from) /.test(action) ? true :
      /^(добавить в|add to) /.test(action) ? false : null);
    if (!/^-?\d+_\d+$/.test(key ?? '') || !like || state === null) return null;
    return { key, title: name(title), artists: artists(bar, 'a[href*="artist"], .audio_page_player__performer, .audio_player__performer, [data-testid="track-artist"]'),
      like, state, playing: !![...bar.querySelectorAll('button, [role="button"]')].find(isPause) };
  }

  const read = ({ SoundCloud: soundCloud, 'YouTube Music': youtube, Spotify: spotify, 'Яндекс Музыка': yandex, 'VK Музыка': vk })[service];
  let writing = false;
  let vkPanelOpening = null;
  let spotifyMembership = null;
  function creditsMatch(credits, artist) {
    if (!artist) return false;
    const split = credit => credit.split(/\s*(?:[,;•·]|\s&\s|\sfeat\.?\s|\sft\.?\s)\s*/u).filter(Boolean);
    if (credits.includes(artist) || credits.join(', ') === artist || credits.join(' & ') === artist) return true;
    const parts = split(artist);
    const listed = credits.flatMap(split);
    return parts.length > 0 && parts.every(part => listed.includes(part));
  }

  function match(request, key = null) {
    const track = read?.();
    const title = identity(request.title);
    const artist = identity(request.artist);
    if (!track || (key !== null && track.key !== key) || !title ||
      (title !== identity(track.title) && title !== identity(track.alternateTitle))) return null;
    const session = navigator.mediaSession?.metadata;
    const credits = track.artists.map(identity).filter(Boolean);
    if (identity(session?.title) === title && identity(session.artist)) credits.push(identity(session.artist));
    if (!creditsMatch(credits, artist)) return null;
    const activeMedia = [...document.querySelectorAll(service === 'VK Музыка' ? 'audio' : 'audio, video')]
      .filter(element => !element.paused && !element.ended && !element.muted && element.currentSrc);
    const media = track.media ?? (activeMedia.length === 1 ? activeMedia[0] : null);
    if (request.duration > 0 && media?.duration > 0 && Number.isFinite(media.duration)
      && Math.abs(request.duration - media.duration) > 4) return null;
    return { ...track, playing: track.playing || !!(media && !media.paused && !media.ended)
      || navigator.mediaSession?.playbackState === 'playing' };
  }

  function waitFor(readValue, scope, timeout = 1400) {
    return new Promise(resolve => {
      let timer;
      const finish = value => {
        observer.disconnect();
        clearTimeout(timer);
        resolve(value);
      };
      const check = () => {
        const value = readValue();
        if (value != null) finish(value);
      };
      const observer = new MutationObserver(check);
      observer.observe(scope, { attributes: true, childList: true, subtree: true });
      timer = setTimeout(() => finish(readValue()), timeout);
      check();
    });
  }

  async function findVkGlobalTrack(request) {
    const key = request.target?.key;
    const existing = match(request, key);
    if (existing) return existing;
    const session = navigator.mediaSession?.metadata;
    if (!session || identity(session.title) !== identity(request.title) ||
      !creditsMatch([identity(session.artist)], identity(request.artist))) return null;

    const header = document.querySelector('#top_audio_layer_place');
    const toggle = button(header, ['аудиоплеер', 'audio player'])
      ?? button(header?.closest('li'), ['аудиоплеер', 'audio player'])
      ?? button(document.querySelector('#page_header'), ['аудиоплеер', 'audio player']);
    if (!toggle) return null;
    if (!vkPanelOpening) {
      vkPanelOpening = (async () => {
        if (toggle.getAttribute('aria-expanded') !== 'true') toggle.click();
        return waitFor(() => match(request, key), document.documentElement, 650);
      })().finally(() => { vkPanelOpening = null; });
    }
    await vkPanelOpening;
    return match(request, key);
  }

  async function spotifyChange(request, current) {
    const list = () => document.querySelector('#curation-sheet-list');
    if (list()) return null;
    current.like.click();
    const result = await waitFor(() => {
      const next = match(request, current.key);
      if (!next) return { stopped: true };
      if (current.state === false && next.state !== false) return { state: true };
      if (current.state === true && next.state === false) return { state: false };
      return list() ? { list: list() } : null;
    }, document.documentElement);
    if (!result?.list) return result?.state ?? null;

    const form = result.list.closest('form');
    const row = one(result.list, '[role="menuitemcheckbox"]', element =>
      usable(element) && !!element.querySelector('[id="listrow-title-spotify:collection:tracks"]'));
    const state = pressed(row);
    const cancel = button(form, ['cancel', 'отмена']) ??
      one(form, 'button', item => usable(item) && ['cancel', 'отмена'].includes(normalize(item.textContent)));
    if (!form || state === null || !match(request, current.key) || !cancel) {
      cancel?.click();
      return null;
    }
    const desired = request.liked ?? !state;
    if (state === desired) {
      cancel.click();
      spotifyMembership = { key: current.key, state, at: Date.now() };
      return state;
    }
    row.click();
    const selected = await waitFor(() => pressed(row) === desired ? true : null, result.list, 400);
    const done = one(form, 'button[type="submit"]') ?? button(form, ['done', 'готово']);
    if (!done || !selected || !match(request, current.key)) {
      cancel.click();
      return null;
    }
    done.click();
    const closed = await waitFor(() => list() ? null : true, document.documentElement, 600);
    if (!closed || !match(request, current.key)) return null;
    spotifyMembership = { key: current.key, state: desired, at: Date.now() };
    return desired;
  }

  async function handle(request) {
    if (!read || request.target?.service && request.target.service !== service) return null;
    const current = service === 'VK Музыка'
      ? await findVkGlobalTrack(request) : match(request, request.target?.key);
    if (!current) {
      if (request.target) return null;
      const session = navigator.mediaSession?.metadata;
      const title = identity(request.title);
      if (!title || title !== identity(session?.title) || !creditsMatch([identity(session.artist)], identity(request.artist)))
        return null;
      return { service, key: '', liked: null, blocked: 'track-verification',
        playing: navigator.mediaSession.playbackState === 'playing' };
    }
    if (!request.target) {
      if (spotifyMembership?.key !== current.key || current.state !== null || Date.now() - spotifyMembership.at > 15000)
        spotifyMembership = null;
      return { service, key: current.key, liked: current.state ?? spotifyMembership?.state ?? null,
        blocked: current.blocked, playing: current.playing };
    }
    if (writing || current.blocked || !current.like) return null;
    if (current.state !== null && current.state === request.liked)
      return { service, key: current.key, liked: current.state };
    writing = true;
    try {
      let liked;
      if (service === 'Spotify') liked = await spotifyChange(request, current);
      else if (typeof request.liked === 'boolean' && current.state !== null) {
        current.like.click();
        liked = await waitFor(() => {
          const next = match(request, current.key);
          if (!next || next.blocked) return service === 'VK Музыка' ? null : { stopped: true };
          return next.state === request.liked ? { state: next.state } : null;
        }, document.documentElement).then(result => result?.state);
      }
      return typeof liked === 'boolean' ? { service, key: current.key, liked } : null;
    } finally { writing = false; }
  }

  api.runtime.onMessage.addListener((message, sender, respond) => {
    if (sender.id !== api.runtime.id || message?.type !== 'island-music-like') return;
    handle(message.request).then(respond, () => respond(null));
    return true;
  });
}
