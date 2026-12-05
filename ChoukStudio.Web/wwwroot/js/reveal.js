// Text blocks fade in once (300 ms, 12 px) — only those below the fold at load time,
// so nothing visible ever flashes. Disabled with prefers-reduced-motion.
const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
const blocks = document.querySelectorAll('.reveal');

if (!reduced && 'IntersectionObserver' in window && blocks.length) {
  const observer = new IntersectionObserver((entries) => {
    for (const entry of entries) {
      if (!entry.isIntersecting) continue;
      entry.target.classList.add('reveal-in');
      entry.target.classList.remove('reveal-pending');
      observer.unobserve(entry.target);
    }
  }, { rootMargin: '0px 0px -10% 0px' });

  for (const block of blocks) {
    if (block.getBoundingClientRect().top > window.innerHeight) {
      block.classList.add('reveal-pending');
      observer.observe(block);
    }
  }
}
