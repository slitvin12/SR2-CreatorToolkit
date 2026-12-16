'use strict';

const find = selector => document.querySelector(selector);
const all = selector => Array.from(document.querySelectorAll(selector));
const english = new URL(location.href).searchParams.get('lang') === 'en';
const localize = (ru, en) => english ? en : ru;
const reduceMotion = matchMedia('(prefers-reduced-motion: reduce)');
const language = find('#language');
const header = find('header');
const menu = find('.menu');
const lightbox = find('#lightbox');
const lightboxImg = find('#lightbox-img');
const lightboxOpen = find('#lightbox-open');
const lightboxCaption = find('#lightbox-caption');
const demo = find('#demo');
const shotLink = find('#shot-link');
const tabs = all('[role="tab"]');
const profile = find('#profile');

if (english) {
  document.documentElement.lang = 'en';
  document.title = 'Creator Toolkit — a mod for Slime Rancher 2';
  all('[data-en]').forEach(el => { el.textContent = el.dataset.en; });
  all('[data-label]').forEach(el => el.setAttribute('aria-label', el.dataset.label));
  all('[data-alt]').forEach(el => { el.alt = el.dataset.alt; });
  language.textContent = 'RU';
  language.lang = 'ru';
  language.setAttribute('aria-label', 'Русский');
}

function languageURL() {
  const url = new URL(location.href);
  if (english) url.searchParams.delete('lang');
  else url.searchParams.set('lang', 'en');
  language.href = url.href;
}
languageURL();
window.addEventListener('hashchange', languageURL);

function setMenu(open) {
  header.classList.toggle('open', open);
  menu.setAttribute('aria-expanded', String(open));
}
menu.addEventListener('click', () => setMenu(!header.classList.contains('open')));
document.addEventListener('click', e => {
  if (!menu.contains(e.target)) setMenu(false);
});
document.addEventListener('keydown', e => {
  if (e.key === 'Escape' && header.classList.contains('open')) {
    setMenu(false);
    menu.focus();
  }
});
header.addEventListener('focusout', e => {
  if (!header.contains(e.relatedTarget)) setMenu(false);
});

const entries = {
  spawn: [
    'media/showcase-spawn.webp',
    localize('Вкладка «Спавн» · кнопка «Выбрать место…»', 'Spawn tab · "Pick a spot…" button'),
    localize("Выбери слайма и нажми «Выбрать место…». Зелёное кольцо покажет, куда его можно поставить. Поверни слайма колёсиком мыши и щёлкни левой кнопкой. В версии 0.10.1 исправлен двойной спавн при количестве 1.",
      "Pick a slime, then choose “Pick a spot…”. Look for the green ring, rotate with the mouse wheel and left-click to place it. Version 0.10.1 fixes duplicate spawns when the amount is set to 1.")
  ],
  map: [
    'media/showcase-island.webp',
    localize('Вкладка «Карта» и родная карта M', 'Map tab & native M world map'),
    localize("Отметь на карте капсулу, гордо или дрона. Компас укажет направление, а радар поможет найти предметы поблизости. Для своих маршрутов можно сохранить до 32 меток.",
      "Mark a treasure pod, Gordo or drone on the map. Follow the compass and use the radar to find nearby items. Save up to 32 waypoints for your own routes.")
  ],
  camera: [
    'media/feat-camera.webp',
    localize('Вкладка «Съёмка» · скриншоты F9', 'Capture tab · F9 lossless shots'),
    localize("Включи плавный поворот камеры или замедли время. Сохрани до 24 ракурсов и возвращайся к ним в разное время суток. По F9 можно снять PNG без интерфейса с увеличением разрешения до 4×.",
      "Set up a smooth pan or slow down time. Save up to 24 camera angles and return at sunset. Press F9 for a clean PNG at up to four times the normal resolution.")
  ],
  fps: [
    'media/feat-hdrp.webp',
    localize('Настройки → Графика и производительность', 'Settings → Graphics & Performance'),
    localize("Выбери DLSS, FSR 2 или TAAU с учётом видеокарты. Задай цель для Авто-FPS и следи за просадками по 1% Low. Вернуть исходные настройки можно кнопкой «Восстановить всё».",
      "Choose DLSS, FSR 2 or TAAU depending on your GPU. Set an FPS target and watch for dips with the 1% low counter. Use Restore All to undo your tweaks.")
  ],
  ranch: [
    'media/feat-ranch.webp',
    localize('Удобство → Фермерский помощник · Ресурсы', 'Utility → Farm Helper · Resources'),
    localize("Собери разбросанные плорты и отправь их в силос, Преобразователь или на рынок. Настрой кормление загонов и сохрани до 16 наборов вакпака для разных вылазок.",
      "Gather loose plorts and send them to a silo, the Refinery or the Plort Market. Set up corral feeding and save up to 16 vacpack loadouts for different trips.")
  ]
};

let current;
function select(tab) {
  const key = tab.dataset.feature;
  if (current === key) return;
  const initial = !current;
  current = key;
  tabs.forEach(other => {
    other.setAttribute('aria-selected', String(other === tab));
    other.tabIndex = other === tab ? 0 : -1;
  });
  profile.setAttribute('aria-labelledby', tab.id);
  const name = tab.getAttribute('aria-label');
  const [imgSrc, whereText, tipText] = entries[key];
  find('#name').textContent = name;
  find('#where').textContent = whereText;
  find('#tip').textContent = tipText;
  demo.src = imgSrc;
  demo.alt = name;
  shotLink.href = imgSrc;
  if (!initial && !reduceMotion.matches) {
    find('.entry').animate([{ opacity: .3, transform: 'translateY(8px)' }, { opacity: 1, transform: 'none' }], { duration: 240 });
    demo.animate([{ opacity: .45, transform: 'scale(.99)' }, { opacity: 1, transform: 'none' }], { duration: 240 });
  }
}

tabs.forEach((tab, i) => {
  tab.addEventListener('click', () => select(tab));
  tab.addEventListener('keydown', e => {
    const dest = { ArrowLeft: (i + tabs.length - 1) % tabs.length, ArrowRight: (i + 1) % tabs.length, Home: 0, End: tabs.length - 1 }[e.key];
    if (dest === undefined) return;
    e.preventDefault();
    tabs[dest].focus();
    select(tabs[dest]);
  });
});
select(tabs[0]);

if (lightbox && typeof lightbox.showModal === 'function') {
  all('[data-lightbox]').forEach(link => link.addEventListener('click', e => {
    if (e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    e.preventDefault();
    const img = link.querySelector('img');
    lightboxImg.src = link.href;
    lightboxImg.alt = img ? img.alt : '';
    lightboxOpen.href = link.href;
    lightboxCaption.textContent = (img && img.alt) || localize('Внутриигровой кадр 1080p HDRP', 'In-game screenshot');
    lightbox.showModal();
  }));
  find('#close').addEventListener('click', () => lightbox.close());
  lightbox.addEventListener('click', e => {
    if (e.target === lightbox) lightbox.close();
  });
}

const scene = find('.scenery img');
const desktop = matchMedia('(min-width: 1101px) and (prefers-reduced-motion: no-preference)');
let scheduled = false;
function depth() {
  if (scheduled) return;
  scheduled = true;
  requestAnimationFrame(() => {
    const fraction = Math.min(1, Math.max(0, scrollY / innerHeight));
    scene.style.transform = desktop.matches ? 'scale(' + (1 + .065 * fraction) + ')' : '';
    scheduled = false;
  });
}
window.addEventListener('scroll', depth, { passive: true });
desktop.addEventListener('change', depth);
