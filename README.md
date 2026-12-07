<div align="center">

# Dynamic Island для Windows

Мини-островок с часами и погодой, раскрывающийся в плеер с текстами песен, и быстрые действия у верхнего края экрана.

[![Релиз](https://img.shields.io/github/v/release/shapezopm/DynamicIsland?label=%D1%80%D0%B5%D0%BB%D0%B8%D0%B7&color=18181b&style=flat-square)](https://github.com/shapezopm/DynamicIsland/releases/latest)
[![Загрузки](https://img.shields.io/github/downloads/shapezopm/DynamicIsland/total?label=%D0%B7%D0%B0%D0%B3%D1%80%D1%83%D0%B7%D0%BA%D0%B8&color=18181b&style=flat-square)](https://github.com/shapezopm/DynamicIsland/releases)
![Windows 10 и 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=flat-square)
![.NET 8 и WPF](https://img.shields.io/badge/.NET%208-WPF-512bd4?style=flat-square)

**[Скачать для Windows](https://github.com/shapezopm/DynamicIsland/releases/latest)** · [Что умеет](#что-умеет) · [Галерея](docs/gallery.md) · [Управление](#управление) · [Оригинал Михаила Котовского](https://github.com/mihailkotovski/DynamicIsland)

<img src="docs/player-demo.gif" width="520" alt="Мини-островок раскрывается в плеер с текстом песни">

</div>

## Что умеет

### Мини-островок и большой плеер

<table>
  <tr>
    <td align="center"><img src="docs/media.png" alt="Компактный плеер" width="400"><br><sub>Компактный плеер</sub></td>
    <td align="center"><img src="docs/player.png" alt="Раскрытый плеер" width="400"><br><sub>Раскрытый плеер</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/mini-settings.png" alt="Что показывать в мини-островке" width="400"><br><sub>Что показывать в мини-островке</sub></td>
    <td align="center"><img src="docs/clock.png" alt="Часы, дата и системные индикаторы" width="400"><br><sub>Часы, дата и системные индикаторы</sub></td>
  </tr>
</table>

В покое островок показывает часы, день недели и погоду, а во время музыки — обложку, строку песни и эквалайзер. Клик или жест вниз раскрывает часы или плеер с управлением треком.

### Тексты песен

Островок ищет текст по треку автоматически или по ручному запросу. Поддерживает синхронные строки, обычный текст и строку у курсора. [Источники и настройки](docs/lyrics-sources.md)

### Меню, настройки и оформление

<table>
  <tr>
    <td align="center"><img src="docs/menu.png" alt="Меню по правому клику" width="400"><br><sub>Меню по правому клику</sub></td>
    <td align="center"><img src="docs/settings.png" alt="Общие настройки" width="400"><br><sub>Общие настройки</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/look.png" alt="Оформление островка" width="400"><br><sub>Оформление островка</sub></td>
    <td align="center"><img src="docs/glass.png" alt="Матовое стекло и звёздный фон" width="400"><br><sub>Матовое стекло и звёздный фон</sub></td>
  </tr>
</table>

В меню собраны настройки и быстрые действия. В оформлении можно изменить масштаб, отступ от края экрана, стекло, фон, акцент, эквалайзер и полосу прогресса.

### Discord

<p align="center"><img src="docs/discord.png" alt="Раздел интеграции Discord" width="420"></p>

Островок показывает голосовой канал и события входа и выхода. Плагин добавляет уведомления о личных сообщениях и упоминаниях. [Подключение Discord](#подключение-discord)

### Запись в OBS

<table>
  <tr>
    <td align="center"><img src="docs/obs-setup.png" alt="Статус подключения OBS" width="400"><br><sub>Статус подключения OBS</sub></td>
    <td align="center"><img src="docs/obs.png" alt="Управление записью" width="400"><br><sub>Управление записью</sub></td>
  </tr>
</table>

Запускайте, приостанавливайте и останавливайте запись из островка. После сохранения можно открыть папку с файлом. Для подключения включите сервер WebSocket в OBS.

### Таймер и пузыри

<p align="center"><img src="docs/timer-bubble.gif" alt="Таймер отделяется от островка" width="600"></p>

<table>
  <tr>
    <td align="center"><img src="docs/timer-set.png" alt="Выбор времени и пресеты" width="300"><br><sub>Выбор времени и пресеты</sub></td>
    <td align="center"><img src="docs/timer.png" alt="Обратный отсчёт и пауза" width="320"><br><sub>Обратный отсчёт и пауза</sub></td>
  </tr>
  <tr>
    <td align="center" colspan="2"><img src="docs/bubbles.png" alt="Плеер, таймер и полка" width="560"><br><sub>Плеер, таймер и полка</sub></td>
  </tr>
</table>

Таймер умеет ставить отсчёт на паузу и подаёт сигнал по окончании. Пока играет музыка, таймер может показываться в отдельном пузыре.

### QR-код с экрана и погода

<table>
  <tr>
    <td align="center"><img src="docs/qr.png" alt="Режимы сканирования QR-кода" width="400"><br><sub>Режимы сканирования QR-кода</sub></td>
    <td align="center"><img src="docs/weather.png" alt="Москва · пример прогноза" width="400"><br><sub>Москва · пример прогноза</sub></td>
  </tr>
</table>

- **QR-код.** Сканирование всего экрана или выбранной области с копированием результата в буфер обмена.
- **Погода.** Температура в мини-островке, а в панели прогноза — ощущаемая температура, ветер и данные по часам.

### Полка и системные уведомления

<table>
  <tr>
    <td align="center"><img src="docs/shelf.png" alt="Полка для файлов" width="400"><br><sub>Полка для файлов</sub></td>
    <td align="center"><img src="docs/volume.png" alt="Индикатор громкости" width="380"><br><sub>Индикатор громкости</sub></td>
  </tr>
</table>

Перетащите файлы на полку, чтобы позже открыть их или перенести в другое приложение. Островок также показывает изменения громкости, зарядку, заряд Bluetooth-устройств, события сети, VPN и режима «Не беспокоить». В настройках доступны автозапуск, скрытие на полном экране и обновления.

## Управление

| Действие | Результат |
| --- | --- |
| Левый клик или жест вниз | Раскрыть островок. Повторный клик сворачивает его. |
| Клик по погоде в мини-островке | Открыть прогноз. |
| Правый клик | Открыть меню с настройками, оформлением и инструментами. |
| Толчок влево или вправо | Следующий или предыдущий трек. |
| Клик по обложке в большом плеере | Перейти в приложение, где играет музыка. |
| Колесо мыши | Изменить громкость. В таймере колесо меняет минуты, в прогнозе прокручивает часы. |
| Ctrl + колесо | Переключить активный источник музыки. |
| Клик по пузырю | Открыть соответствующую панель, например таймер или запись OBS. |

## Скачать

Скачайте **`DynamicIsland.exe`** из раздела **Assets** последнего релиза и запустите его. Поддерживаются Windows 10 версии 2004 (сборка 19041) и новее и Windows 11, x64. Приложение готово к запуску сразу после скачивания. [Последний релиз](https://github.com/shapezopm/DynamicIsland/releases/latest)

### Подключение Discord

Для голосового канала доступно прямое подключение. Для личных сообщений и упоминаний скачайте **`DiscordPlugins.zip`** из **Assets** и распакуйте папку `Plugins`.

| Клиент | Как подключить |
| --- | --- |
| **BetterDiscord** | Установите плагин из меню островка или скопируйте `DynamicIslandDiscordBridge.plugin.js` из `Plugins/BetterDiscord` в папку плагинов BetterDiscord. Включите плагин в Discord. |
| **Vencord** | В `Plugins/Vencord` запустите `Install-DynamicIslandVencord.cmd` рядом с `DynamicIslandVencord-Build.zip`. [Установка и проверка](scripts/vencord-setup/README.md) |

<details>
<summary><strong>Сеть, шрифты и 3D-модели</strong></summary>

Медиасеансы читаются через Windows. Поиск текстов передаёт выбранным источникам данные трека или ручной запрос. Для прогноза используются координаты выбранного места и Open-Meteo. OBS подключается по локальному WebSocket.

В сборке используются Unbounded (SIL OFL 1.1) и SF Pro. [О шрифтах](Fonts/README.md)

Рендеры устройств подготовлены в Blender. Исходные модели распространяются по лицензии [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

| Устройство | Модель |
| --- | --- |
| Вкладыши | [AirPods (3ᵉ génération)](https://sketchfab.com/3d-models/airpods-3e-generation-ed331e742ab944e683dcddd59ab0713e), автор [polyman](https://sketchfab.com/Polyman_3D). Кейс убран. |
| Накладные наушники | [Airpods max sky blue](https://sketchfab.com/3d-models/airpods-max-sky-blue-3d0643db08fc4ef89bda55a74077ece4), автор [polyman](https://sketchfab.com/ely.haddad). Перекрашены в серебро. |
| Колонка | [JBL Charge 3 speaker](https://sketchfab.com/3d-models/jbl-charge-3-speaker-661f85fe3e4048f59785b2a75ffa52f8), автор [Aleksei Rozumnyi](https://sketchfab.com/Aleksei.Rozumnyi). |

</details>
