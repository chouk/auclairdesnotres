// Revalidation boucle 1 : BUG-05/06/07 dans le DOM réel + axe-core toutes impacts, FR/EN, admin connecté.
const { test, expect } = require('@playwright/test');
const AxeBuilder = require('@axe-core/playwright').default;
const fs = require('fs');
const ADMIN_EMAIL = process.env.ADMIN_EMAIL, ADMIN_PASSWORD = process.env.ADMIN_PASSWORD;
const pub = ['/', '/seances', '/seances/famille', '/seances/couple', '/seances/portrait-artistique', '/seances/couple/une-soiree-au-canal-de-lachine',
  '/experience', '/tarifs', '/a-propos', '/faq', '/reserver', '/reserver/merci', '/confidentialite', '/mentions-legales',
  '/en', '/en/sessions', '/en/sessions/family', '/en/sessions/couple', '/en/sessions/family/sunday-morning-at-home', '/en/experience',
  '/en/pricing', '/en/about', '/en/faq', '/en/book', '/en/book/thank-you', '/en/privacy', '/en/legal-notice', '/page-inexistante', '/en/nope'];
const tags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'best-practice'];

for (const w of [360, 1440]) {
  test(`axe toutes impacts, ${pub.length} pages à ${w}px`, async ({ page }) => {
    await page.setViewportSize({ width: w, height: 900 });
    const all = {};
    for (const p of pub) {
      const r = await page.goto(p);
      const res = await new AxeBuilder({ page }).withTags(tags).analyze();
      all[p] = { status: r.status(), v: res.violations.map(v => ({ id: v.id, impact: v.impact, n: v.nodes.length, target: v.nodes.slice(0, 3).map(n => n.target.join(' ')) })) };
    }
    fs.writeFileSync(`axe-reval-${w}.json`, JSON.stringify(all, null, 1));
    const bad = Object.entries(all).flatMap(([p, x]) => x.v.map(v => `${p}: ${v.id} (${v.impact})`));
    expect(bad).toEqual([]);
  });
}

test('BUG-05 : nom accessible des cartes = texte visible, atteignables par « N° xx »', async ({ page }) => {
  for (const p of ['/', '/seances', '/seances/famille', '/en/sessions/family']) {
    await page.goto(p);
    const cards = page.locator('a.story-card__link');
    const n = await cards.count();
    expect(n, p).toBeGreaterThan(0);
    for (let i = 0; i < n; i++) {
      const c = cards.nth(i);
      expect(await c.getAttribute('aria-labelledby')).toBeNull();
      expect(await c.getAttribute('aria-label')).toBeNull();
      const visible = (await c.innerText()).replace(/\s+/g, ' ').trim();
      const num = visible.match(/N°\s*\d+/)[0];
      // comme une commande vocale « cliquer N° 05 »
      await expect(page.getByRole('link', { name: new RegExp(num.replace(/\s+/, '\\s*')) }).first()).toBeVisible();
    }
  }
});

test('BUG-06 : plan des titres sans saut de niveau (FR/EN), h2 masqué invisible', async ({ page }) => {
  for (const p of ['/', '/seances', '/seances/famille', '/seances/couple/une-soiree-au-canal-de-lachine', '/tarifs', '/en/sessions', '/en/sessions/couple', '/en/pricing', '/experience', '/faq', '/reserver']) {
    await page.goto(p);
    const levels = await page.$$eval('h1,h2,h3,h4,h5,h6', hs => hs.map(h => +h.tagName[1]));
    expect(levels.filter(l => l === 1).length, p).toBe(1);
    for (let i = 1; i < levels.length; i++) expect(levels[i] - levels[i - 1], `${p} ${levels.join(',')}`).toBeLessThanOrEqual(1);
  }
  await page.goto('/tarifs');
  const box = await page.locator('#grille-tarifs').boundingBox();
  expect(box.width).toBeLessThanOrEqual(1);
});

test('BUG-07 : repères nommés et uniques ; « Réserver » dans un aside ; onglet fonctionnel', async ({ page }) => {
  for (const [p, w] of [['/', 360], ['/', 1440], ['/en/pricing', 1440], ['/seances/famille', 360]]) {
    await page.setViewportSize({ width: w, height: 900 });
    await page.goto(p);
    const navs = await page.$$eval('nav', ns => ns.filter(n => n.checkVisibility()).map(n => n.getAttribute('aria-label') || ''));
    expect(new Set(navs).size, navs.join(' | ')).toBe(navs.length);
    const outside = await page.$$eval('body *', els => els.filter(e => {
      if (!e.matches('a,button,input,p,img,h1,h2,h3')) return false;
      return !e.closest('header,nav,main,footer,aside,[role=dialog],dialog,.skip-link') && e.offsetParent !== null; }).map(e => e.outerHTML.slice(0, 80)));
    expect(outside, p).toEqual([]);
    expect(await page.locator('aside.sticky-book-region > a.sticky-book').count()).toBe(1);
  }
  // onglet : apparaît après défilement, mène au formulaire ; absent sur /reserver
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto('/');
  await page.mouse.wheel(0, 2500); await page.waitForTimeout(400); await page.mouse.wheel(0, -200); await page.waitForTimeout(500);
  const tab = page.locator('[data-sticky-book]');
  await expect(tab).not.toHaveClass(/is-hidden/);
  const bb = await tab.boundingBox();
  expect(Math.round(bb.y + bb.height)).toBe(800);
  await tab.click(); await expect(page).toHaveURL(/\/reserver$/);
  expect(await page.locator('[data-sticky-book]').count()).toBe(0);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto('/en'); await page.mouse.wheel(0, 2500); await page.waitForTimeout(400); await page.mouse.wheel(0, -200); await page.waitForTimeout(500);
  const b2 = await page.locator('[data-sticky-book]').boundingBox();
  expect(Math.round(b2.x + b2.width)).toBe(1440);
});

test('axe admin connecté (demandes, histoires, tarifs, témoignages, images du site)', async ({ page }) => {
  await page.goto('/admin/connexion');
  await page.fill('#email', ADMIN_EMAIL); await page.fill('#password', ADMIN_PASSWORD);
  await Promise.all([page.waitForURL(/admin\/demandes/), page.click('button[type=submit]')]);
  const all = {};
  for (const p of ['/admin/connexion', '/admin/demandes', '/admin/demandes/1', '/admin/histoires', '/admin/histoires/ajouter', '/admin/histoires/1/modifier', '/admin/tarifs', '/admin/temoignages', '/admin/images-du-site']) {
    const r = await page.goto(p);
    const res = await new AxeBuilder({ page }).withTags(tags).analyze();
    all[p] = { status: r.status(), v: res.violations.map(v => ({ id: v.id, impact: v.impact, n: v.nodes.length, target: v.nodes.slice(0, 2).map(n => n.target.join(' ')) })) };
  }
  fs.writeFileSync('axe-reval-admin.json', JSON.stringify(all, null, 1));
  expect(Object.values(all).every(x => x.status === 200)).toBe(true);
});

// BUG-09 (revalidation boucle 1) : échec volontaire tant que le nav du menu et celui du pied portent le même nom.
test('BUG-09 : repères uniques aussi menu ouvert (axe landmark-unique)', async ({ page }) => {
  for (const w of [360, 1440]) {
    await page.setViewportSize({ width: w, height: 900 });
    await page.goto('/');
    await page.locator('.menu-toggle').click();
    await page.waitForTimeout(400);
    const res = await new AxeBuilder({ page }).withTags(tags).analyze();
    expect(res.violations.map(v => `${w}px ${v.id}: ${v.nodes.map(n => n.target.join(' ')).join(', ')}`)).toEqual([]);
  }
});
