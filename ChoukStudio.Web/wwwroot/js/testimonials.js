// Testimonials (R.8 §13): real buttons PREV / NEXT and dots, no autoplay.
// Without JavaScript every testimonial stays visible, stacked.
for (const track of document.querySelectorAll('[data-testimonials]')) {
  const section = track.closest('section');
  const items = [...track.querySelectorAll('.testimonial')];
  const controls = section?.querySelector('[data-controls]');
  if (!controls || items.length < 2) continue;

  const dots = [...controls.querySelectorAll('[data-go]')];
  let index = 0;

  const show = (i) => {
    index = (i + items.length) % items.length;
    items.forEach((item, n) => { item.hidden = n !== index; });
    dots.forEach((dot, n) => dot.setAttribute('aria-current', n === index ? 'true' : 'false'));
  };

  track.setAttribute('aria-live', 'polite');
  section.classList.add('js-testimonials');
  controls.hidden = false;
  controls.querySelector('[data-prev]').addEventListener('click', () => show(index - 1));
  controls.querySelector('[data-next]').addEventListener('click', () => show(index + 1));
  dots.forEach((dot) => dot.addEventListener('click', () => show(Number(dot.dataset.go))));
  show(0);
}
