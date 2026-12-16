<p align="center">
  <a href="https://slitvin12.github.io/SR2-CreatorToolkit/"><img src="docs/media/banner.webp" width="100%" alt="Creator Toolkit 0.10.1 — меню творца, карта, кинокамера и HDRP-оптимизация для Slime Rancher 2"></a>
</p>

<p align="center">
  <a href="https://github.com/slitvin12/SR2-CreatorToolkit/releases/download/v0.10.1/CreatorToolkit-0.10.1.zip"><img src="docs/media/btn-download.png" width="35%" alt="Скачать Creator Toolkit v0.10.1"></a>
  <a href="docs/MANUAL.md"><img src="docs/media/btn-manual.png" width="30%" alt="Открыть полное руководство"></a>
  <a href="https://slitvin12.github.io/SR2-CreatorToolkit/"><img src="docs/media/btn-site.png" width="28%" alt="Открыть сайт мода"></a>
</p>

<p align="center">
  <strong>Расставляй слаймов, исследуй острова и снимай видео в Slime Rancher 2. Меню открывается по Insert.</strong><br>
  <a href="#установка">Установка</a> · <a href="https://github.com/slitvin12/SR2-CreatorToolkit/releases/tag/v0.10.1">Релиз 0.10.1</a> · <a href="docs/MANUAL.md">Полное руководство</a> · <a href="https://slitvin12.github.io/SR2-CreatorToolkit/?lang=en" lang="en">English</a>
</p>

## Всё управление в одном меню

Загрузи сохранение и нажми **Insert** в игре (клавишу можно сменить в настройках) — откроется меню на **9 языках** (`RU`, `EN`, `FR`, `DE`, `ES`, `ZH`, `JA`, `KO`, `PT`), которое само подстраивается под язык игры.

<p align="center">
  <a href="https://slitvin12.github.io/SR2-CreatorToolkit/#features"><img src="docs/media/showcase-spawn.webp" width="49%" alt="Вкладка спавна: поиск, фильтр лучистых слаймов и выбор места курсором"></a>
  <a href="https://slitvin12.github.io/SR2-CreatorToolkit/#features"><img src="docs/media/showcase-island.webp" width="49%" alt="Карта Острова Классики и быстрый телепорт к каждому биому"></a>
</p>

Создавай слаймов, лучистых, гордо и ресурсы прямо в точке под курсором, следи за капсулами и узлами на мини-карте, снимай чистые кадры без интерфейса и ускоряй игру через нативный **DLSS / FSR 2**.

## Главные инструменты

| Модуль | Что умеет | Где найти в меню |
| :--- | :--- | :--- |
| <img src="docs/media/icon-spawn.webp" width="40" alt="" align="absmiddle"> **Спавн и выбор места** | Полный каталог игры (слаймы, лучистые, ларго, гордо, еда, плорты, гаджеты) и точная расстановка курсором с поворотом. | Вкладка **Спавн** · кнопка **Выбрать место…** |
| <img src="docs/media/icon-map.webp" width="40" alt="" align="absmiddle"> **Карта и Остров Классики** | Живой атлас, мини-карта, компас, 32 свои метки, радар на 25–250 м и телепорты по всем 6 биомам [Classic Slimes](https://github.com/slitvin12/ClassicSlimes). | Вкладка **Карта** и родная карта **M** |
| <img src="docs/media/icon-camera.webp" width="40" alt="" align="absmiddle"> **Кинокамера и 4K-снимки** | Плавный поворот, автоповорот, «Режиссёр сцены», 24 закладки камеры, скорость времени `×0.05–×5` и чистые PNG без HUD (до 8K). | Вкладка **Съёмка** · клавиша **F9** |
| <img src="docs/media/icon-fps.webp" width="40" alt="" align="absmiddle"> **HDRP-апскейл и Авто-FPS** | Нативные **DLSS / DLAA / FSR 2 / TAAU** при чётком HUD, отключение 12 тяжёлых HDRP-проходов, **Авто-FPS** и телеметрия `1% Low`. | **Настройки → Графика и производительность** |
| <img src="docs/media/icon-ranch.webp" width="40" alt="" align="absmiddle"> **Умное ранчо и кооператив** | Сбор свободных плортов, умный курятник, мгновенное созревание садов, пресеты вакпака и официальный SDK **Lycoreia**. | **Удобство → Фермерский помощник** · **Ресурсы** |

[Посмотреть все возможности на сайте →](https://slitvin12.github.io/SR2-CreatorToolkit/#features)

## Установка

Нужны **Slime Rancher 2 1.3.0** для Windows и [MelonLoader 0.7+](https://github.com/LavaGang/MelonLoader/releases).

1. Закрой игру и сделай резервную копию сохранений.
2. Установи MelonLoader, один раз запусти игру и закрой её, чтобы появилась папка `Mods`.
3. [Скачай CreatorToolkit-0.10.1.zip](https://github.com/slitvin12/SR2-CreatorToolkit/releases/download/v0.10.1/CreatorToolkit-0.10.1.zip) (или отдельный `CreatorToolkit.dll`) и положи `CreatorToolkit.dll` прямо в `Slime Rancher 2\Mods`.
4. Запусти игру, загрузи сейв и нажми **Insert** (**Fn + Insert** на части ноутбуков).

```text
Slime Rancher 2/
└── Mods/
    └── CreatorToolkit.dll
```

<details>
<summary><b>Как проверить, что мод загрузился?</b></summary>

В файле `MelonLoader\Latest.log` найди строку `CreatorToolkit 0.10.1 initialized`. Если не хочется держать меню на **Insert**, переназначь клавишу в **Настройки → Клавиша меню**. Контрольные суммы опубликованы в [SHA256SUMS.txt](https://github.com/slitvin12/SR2-CreatorToolkit/releases/download/v0.10.1/SHA256SUMS.txt).

</details>

<details>
<summary><b>Как работает с Lycoreia, Classic Slimes, SlimeMap и SlimeFPS?</b></summary>

- **Lycoreia 2.x (кооп):** подключается автоматически через официальный SDK v1, показывает друзей на мини-карте, соблюдает правило хоста «Разрешить читы» и синхронизирует созданных акторов.
- **[Classic Slimes 1.4.0+](https://github.com/slitvin12/ClassicSlimes):** открывает вкладку **Остров Классики**, контурную мини-карту, 2 узла карты, метку Древнего портала и телепорты ко всем биомам (при отсутствии мода полностью скрыто без предупреждений).
- **[SlimeMap](https://github.com/slitvin12/SlimeMap) и [SlimeFPS](https://github.com/slitvin12/SlimeFPS):** если нужны только мини-карта или только ускорение FPS, поставь отдельный мод — Creator Toolkit сам уступит ему экран без дублей.

</details>

<details>
<summary><b>Что меняется в сохранении?</b></summary>

Настройки, метки и закладки камеры хранятся в отдельной папке `UserData\CreatorToolkit\`. Изменения на ранчо могут попасть в сохранение. Перед экспериментами сделай резервную копию — удаление DLL не отменяет уже сохранённые изменения.

</details>

## Документация

[Изменения в 0.10.1](docs/MANUAL.md#новое-в-0101) · [Все 9 вкладок](docs/MANUAL.md#обзор-9-вкладок) · [Рецепты спавна](docs/MANUAL.md#быстрый-старт-и-рецепты-спавна) · [Сборка из исходников](docs/MANUAL.md#сборка-из-исходников) · [Сообщить об ошибке](https://github.com/slitvin12/SR2-CreatorToolkit/issues)

---

Автор мода — [slitvin12](https://github.com/slitvin12). Creator Toolkit — бесплатный неофициальный фанатский мод под лицензией [MIT](LICENSE). Slime Rancher 2 и игровые материалы © Monomi Park. [Подробнее о материалах](THIRD-PARTY-NOTICES.md).
