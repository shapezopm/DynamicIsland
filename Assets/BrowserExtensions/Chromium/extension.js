'use strict';

if (!globalThis.islandHandoffAttached) {
  globalThis.islandHandoffAttached = true;
  const api = globalThis.browser ?? chrome;
  const pause = startIslandMediaHandoff(at => {
    void api.runtime.sendMessage({ type: 'island-media-started', at }).catch(() => {});
  });
  api.runtime.onMessage.addListener((message, _sender, respond) => {
    if (message?.type === 'island-media-identity') {
      const current = navigator.mediaSession?.metadata;
      respond(current ? { title: current.title, artist: current.artist } : null);
      return;
    }
    if (message?.type === 'island-media-pause') pause(message.at);
  });
}
