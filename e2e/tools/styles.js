// Mesure des styles calculés vs design system (R.2, R.4, R.8) à 360 et 1440 px.
const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch({ executablePath: '/usr/bin/google-chrome', args: ['--no-sandbox'] });
  const p = await b.newPage();
  const probe = async (url, w, sels) => {
    await p.setViewportSize({ width: w, height: 900 }); await p.goto('http://127.0.0.1:5016' + url);
    return p.evaluate(sels => Object.fromEntries(sels.map(s => { const e = document.querySelector(s); if (!e) return [s, 'ABSENT'];
      const c = getComputedStyle(e); return [s, `${c.fontFamily.split(',')[0]} ${c.fontSize} ${c.fontWeight} ${c.fontStyle} lh=${c.lineHeight} col=${c.color} bg=${c.backgroundColor}`]; })), sels);
  };
  for (const w of [360, 1440]) {
    console.log('== ' + w);
    console.log(await probe('/', w, ['body', 'main p', 'h1', '.story-card__num', '.story-card__title', '.site-header', '.lang-switch [aria-current]', '.cta', '.site-footer']));
    console.log(await probe('/seances/couple/une-soiree-au-canal-de-lachine', w, ['.story-header__num, [class*="story-header"] [class*="num"]', 'h1']));
    console.log(await probe('/reserver', w, ['.btn-submit', '.field__input', '.field__label']));
    console.log(await probe('/tarifs', w, ['[class*="price"] [class*="amount"], .pricing__price']));
  }
  await b.close();
})();
