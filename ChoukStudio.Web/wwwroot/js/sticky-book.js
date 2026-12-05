// "Réserver" tab / bar (R.8 §5): appears once the opening is scrolled past,
// hides when scrolling down fast, comes back when scrolling up.
const bar = document.querySelector('[data-sticky-book]');

if (bar) {
  const hero = document.querySelector('[data-hero]');
  const threshold = () => (hero ? hero.offsetTop + hero.offsetHeight * 0.6 : 240);
  let lastY = window.scrollY;
  let ticking = false;

  const update = () => {
    const y = window.scrollY;
    const delta = y - lastY;
    if (y < threshold()) bar.classList.add('is-hidden');
    else if (delta > 12) bar.classList.add('is-hidden');
    else if (delta < -4) bar.classList.remove('is-hidden');
    lastY = y;
    ticking = false;
  };

  // Keyboard users always get it back when it receives focus.
  bar.addEventListener('focus', () => bar.classList.remove('is-hidden'));
  window.addEventListener('scroll', () => {
    if (!ticking) { requestAnimationFrame(update); ticking = true; }
  }, { passive: true });
  update();
}
