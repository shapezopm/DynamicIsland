// DynamicIsland Zen media tabs. Loaded in Zen's browser window by Arc 2.0.
(() => {
  'use strict';
  const { gBrowser } = window;
  if (!gBrowser || window.islandZenMediaTabs) return;
  window.islandZenMediaTabs = true;

  const states = new WeakMap();
  const watchedTabs = new Map();
  let lastWheelAt = -Infinity;

  const allTabs = () => Array.from(window.gZenWorkspaces?.allStoredTabs || gBrowser.tabs);
  const getController = tab => tab.linkedBrowser?.browsingContext?.mediaController;
  const getURI = tab => tab.linkedBrowser?.currentURI;
  const mediaHost = tab => {
    const uri = getURI(tab);
    return uri?.schemeIs('https') ? uri.host : '';
  };
  const playing = controller => controller?.isPlaying === true;

  function update(tab, allowHandoff = true) {
    const controller = getController(tab);
    const url = getURI(tab)?.spec;
    const previous = states.get(tab);
    const isPlaying = playing(controller);
    const audible = isPlaying && tab.hasAttribute('soundplaying') && !tab.hasAttribute('muted');
    const knownMedia = isPlaying || controller?.isActive || (previous?.knownMedia && previous.url === url);
    tab.toggleAttribute('island-media-paused', !!knownMedia && !isPlaying);
    states.set(tab, { audible, knownMedia, url });

    // Match the existing handoff only between these two sites. Other tabs can
    // participate in the explicit wheel gesture without being auto-paused.
    if (!allowHandoff || !audible || previous?.audible || tab !== gBrowser.selectedTab) return;
    const host = mediaHost(tab);
    const other = host === 'www.youtube.com' ? 'soundcloud.com' :
      host === 'soundcloud.com' ? 'www.youtube.com' : '';
    if (!other) return;
    for (const candidate of allTabs()) {
      if (mediaHost(candidate) === other && playing(getController(candidate))) {
        getController(candidate).pause('user');
      }
    }
  }

  function watch(tab, allowHandoff) {
    const controller = getController(tab);
    const old = watchedTabs.get(tab);
    if (old?.controller !== controller) {
      old?.controller.removeEventListener('playbackstatechange', old.listener);
      watchedTabs.delete(tab);
      if (controller) {
        const listener = () => update(tab);
        controller.addEventListener('playbackstatechange', listener);
        watchedTabs.set(tab, { controller, listener });
      }
    }
    update(tab, allowHandoff);
  }

  function switchMedia(event) {
    if (!event.ctrlKey || event.altKey || event.shiftKey || event.metaKey || !event.deltaY ||
        !event.target.closest?.('#tabbrowser-tabs, #zen-essentials-container, #zen-media-controls-toolbar')) return;
    const tabs = allTabs().filter(tab => {
      if (tab.closing || tab.hasAttribute('pending')) return false;
      const controller = getController(tab);
      const state = states.get(tab);
      return typeof controller?.play === 'function' &&
        (controller.isActive || playing(controller) || (state?.knownMedia && state.url === getURI(tab)?.spec));
    });
    if (tabs.length < 2) return;
    const current = playing(getController(gBrowser.selectedTab)) ? gBrowser.selectedTab :
      tabs.find(tab => playing(getController(tab))) ?? gBrowser.selectedTab;
    const direction = Math.sign(event.deltaY);
    const index = tabs.indexOf(current);
    const next = tabs[index < 0 ? (direction > 0 ? 0 : tabs.length - 1) :
      (index + direction + tabs.length) % tabs.length];
    event.preventDefault();
    event.stopPropagation();
    if (performance.now() - lastWheelAt < 250) return;
    lastWheelAt = performance.now();
    gBrowser.selectedTab = next;
    for (const tab of tabs) {
      if (tab !== next && playing(getController(tab))) getController(tab).pause('user');
    }
    if (!playing(getController(next))) getController(next).play();
  }

  function init() {
    const style = document.createElementNS('http://www.w3.org/1999/xhtml', 'style');
    style.textContent = `
      .tabbrowser-tab[island-media-paused] .tab-icon-overlay[soundplaying]:not([muted], [activemedia-blocked]) {
        visibility: hidden !important;
      }
    `;
    document.documentElement.append(style);
    for (const tab of allTabs()) watch(tab, false);
    for (const type of ['TabOpen', 'TabSelect', 'TabAttrModified']) {
      window.addEventListener(type, event => {
        if (event.target.matches?.('.tabbrowser-tab')) watch(event.target, type !== 'TabSelect');
      });
    }
    window.addEventListener('TabClose', event => {
      const old = watchedTabs.get(event.target);
      old?.controller.removeEventListener('playbackstatechange', old.listener);
      watchedTabs.delete(event.target);
    });
    window.addEventListener('wheel', switchMedia, { capture: true, passive: false });
  }

  if (document.readyState === 'complete') init();
  else window.addEventListener('load', init, { once: true });
})();
