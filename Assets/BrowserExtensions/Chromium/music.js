'use strict';

const api = globalThis.browser ?? chrome;
const code = document.querySelector('#code');
const status = document.querySelector('#status');
const connection = document.querySelector('#connection');
const pairing = document.querySelector('#pairing');
const codeError = document.querySelector('#code-error');
const disconnect = document.querySelector('#disconnect');
let statusVersion = 0;

function setStatus(state, message) {
  connection.dataset.state = state;
  if (status.textContent !== message) status.textContent = message;
}

function setCodeError(message) {
  codeError.hidden = !message;
  codeError.textContent = message;
  code.setAttribute('aria-invalid', String(!!message));
}

async function show() {
  const version = ++statusVersion;
  try {
    const { musicCode } = await api.storage.local.get('musicCode');
    const ready = musicCode && await api.runtime.sendMessage({ type: 'island-music-status' });
    if (version !== statusVersion) return;
    disconnect.hidden = !musicCode;
    pairing.hidden = !!ready;
    setStatus(ready ? 'connected' : musicCode ? 'waiting' : 'idle', ready ? 'Остров подключён.' :
      musicCode ? 'Ожидаю остров. Проверьте код и запустите приложение.' : 'Скопируйте код в острове.');
  } catch {
    if (version === statusVersion) setStatus('error', 'Не удалось проверить подключение.');
  }
}

code.addEventListener('input', () => setCodeError(''));

document.querySelector('form').addEventListener('submit', async event => {
  event.preventDefault();
  const value = code.value.trim();
  if (!/^[a-f0-9]{64}$/i.test(value)) {
    setCodeError('Вставьте код из острова целиком.');
    return;
  }
  try {
    await api.storage.local.set({ musicCode: value });
    code.value = '';
    setCodeError('');
    await show();
  } catch {
    setCodeError('Не удалось сохранить код.');
  }
});
disconnect.addEventListener('click', async () => {
  try {
    await api.storage.local.remove('musicCode');
    await show();
    code.focus();
  } catch {
    setStatus('error', 'Не удалось отключить браузер.');
  }
});
void show();
setInterval(show, 800);

const autoPause = document.querySelector('#auto-pause');
const allSites = document.querySelector('#all-sites');
const handoffStatus = document.querySelector('#handoff-status');
const webAccess = { origins: ['http://*/*', 'https://*/*'] };

async function refreshHandoffSettings() {
  const [{ autoPause: enabled }, granted] = await Promise.all([
    api.storage.local.get({ autoPause: true }), api.permissions.contains(webAccess),
  ]);
  autoPause.checked = enabled;
  allSites.checked = granted;
  autoPause.disabled = allSites.disabled = false;
}

autoPause.addEventListener('change', async () => {
  try {
    await api.storage.local.set({ autoPause: autoPause.checked });
  } catch {
    await refreshHandoffSettings();
  }
});

allSites.addEventListener('change', async () => {
  allSites.disabled = true;
  handoffStatus.hidden = true;
  try {
    if (allSites.checked) await api.permissions.request(webAccess);
    else await api.permissions.remove(webAccess);
    if (!await api.runtime.sendMessage({ type: 'island-handoff-configure' }))
      throw new Error('registration failed');
  } catch {
    handoffStatus.textContent = 'Не удалось обновить доступ к сайтам.';
    handoffStatus.hidden = false;
  } finally {
    await refreshHandoffSettings();
  }
});

void refreshHandoffSettings().catch(() => {});
