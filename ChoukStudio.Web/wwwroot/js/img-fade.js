// Dominant-colour background immediately, then a 250 ms fade to the sharp image (R.9).
// The CSP forbids inline styles, so the colour travels in data-bg and is applied here
// through the CSSOM. Opening images (fetchpriority=high) and [data-no-fade] never fade.
const HEX = /^#[0-9a-f]{6}$/i;

for (const img of document.querySelectorAll('img[data-bg]')) {
  const pic = img.closest('picture');
  const color = img.dataset.bg;
  if (pic && HEX.test(color)) pic.style.backgroundColor = color;

  const fade = img.classList.contains('fade') && !img.closest('[data-no-fade]') && !img.complete;
  if (!fade) continue;
  img.classList.add('js-fade');
  const done = () => img.classList.add('is-loaded');
  img.addEventListener('load', done, { once: true });
  img.addEventListener('error', done, { once: true });
}
