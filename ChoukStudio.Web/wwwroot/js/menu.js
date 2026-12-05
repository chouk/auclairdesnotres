// Full-screen menu (R.8 §2): focus trap, Escape, focus returned to the menu button,
// page scroll locked, aria-expanded kept in sync.
const menu = document.getElementById('menu');
const opener = document.querySelector('[data-menu-open]');

if (menu && opener) {
  const closer = menu.querySelector('[data-menu-close]');
  const focusable = () => [...menu.querySelectorAll('a[href], button:not([disabled])')].filter((el) => el.offsetParent !== null);
  const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  const onKey = (event) => {
    if (event.key === 'Escape') { event.preventDefault(); close(); return; }
    if (event.key !== 'Tab') return;
    const items = focusable();
    if (items.length === 0) return;
    const first = items[0];
    const last = items[items.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  };

  function open() {
    menu.hidden = false;
    document.body.classList.add('menu-open');
    opener.setAttribute('aria-expanded', 'true');
    requestAnimationFrame(() => menu.classList.add('is-open'));
    document.addEventListener('keydown', onKey);
    (closer || focusable()[0])?.focus();
  }

  function close() {
    menu.classList.remove('is-open');
    document.body.classList.remove('menu-open');
    opener.setAttribute('aria-expanded', 'false');
    document.removeEventListener('keydown', onKey);
    const hide = () => { menu.hidden = true; };
    if (reduced) hide(); else setTimeout(hide, 300);
    opener.focus();
  }

  opener.addEventListener('click', open);
  closer?.addEventListener('click', close);
  // Same-page anchors close the menu too.
  menu.querySelectorAll('a[href^="#"]').forEach((a) => a.addEventListener('click', close));
}
