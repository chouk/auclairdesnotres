// Responsive (360/768/1024/1440), débordement horizontal, captures, accessibilité axe-core.
const { test, expect } = require('@playwright/test');
const AxeBuilder = require('@axe-core/playwright').default;
const fs = require('fs');

const pages = ['/', '/seances', '/seances/famille', '/seances/couple/une-soiree-au-canal-de-lachine', '/experience', '/tarifs',
  '/a-propos', '/faq', '/reserver', '/confidentialite', '/en', '/en/sessions/family/sunday-morning-at-home', '/en/book', '/page-inexistante'];
const shots = { '/': 'accueil', '/seances/famille': 'categorie-famille', '/seances/couple/une-soiree-au-canal-de-lachine': 'histoire',
  '/tarifs': 'tarifs', '/reserver': 'reserver', '/en': 'en-home' };
const widths = [360, 768, 1024, 1440];
const report = { overflow: [], axe: {} };

for (const w of widths) {
  test(`responsive ${w}px : aucun débordement horizontal + captures`, async ({ page }) => {
    await page.setViewportSize({ width: w, height: 900 });
    for (const p of pages) {
      await page.goto(p);
      await page.waitForLoadState('networkidle');
      const o = await page.evaluate(() => {
        const vw = document.documentElement.clientWidth;
        const offenders = [...document.querySelectorAll('body *')].filter(e => {
          const r = e.getBoundingClientRect(); return r.width > 0 && r.right > vw + 1 && getComputedStyle(e).position !== 'fixed';
        }).slice(0, 3).map(e => e.tagName.toLowerCase() + '.' + (e.className || '').toString().split(' ')[0]);
        return { scroll: document.documentElement.scrollWidth, vw, offenders };
      });
      if (o.scroll > o.vw + 1) report.overflow.push({ w, p, ...o });
      if (shots[p]) {
        // Les animations d'apparition (reveal) sont forcées visibles pour la capture pleine page.
        await page.evaluate(async () => { for (let y = 0; y < document.body.scrollHeight; y += 600) { window.scrollTo(0, y); await new Promise(r => setTimeout(r, 60)); } window.scrollTo(0, 0); });
        await page.waitForTimeout(400);
        await page.screenshot({ path: `../../livrables/captures/${shots[p]}-${w}.png`, fullPage: true });
      }
    }
    fs.writeFileSync(`overflow-${w}.json`, JSON.stringify(report.overflow.filter(x => x.w === w), null, 1));
    expect(report.overflow.filter(x => x.w === w), JSON.stringify(report.overflow)).toEqual([]);
  });
}

for (const w of [360, 1440]) {
  test(`accessibilité axe-core WCAG 2.1 AA à ${w}px`, async ({ page }) => {
    await page.setViewportSize({ width: w, height: 900 });
    const all = {};
    for (const p of pages) {
      await page.goto(p);
      const res = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'best-practice']).analyze();
      all[p] = res.violations.map(v => ({ id: v.id, impact: v.impact, n: v.nodes.length, help: v.help, target: v.nodes.slice(0, 3).map(n => n.target.join(' ')) }));
    }
    fs.writeFileSync(`axe-${w}.json`, JSON.stringify(all, null, 1));
    const serious = Object.entries(all).flatMap(([p, vs]) => vs.filter(v => ['serious', 'critical'].includes(v.impact)).map(v => `${p}: ${v.id}`));
    expect(serious).toEqual([]);
  });
}

test('accessibilité clavier : lien d’évitement puis focus visible', async ({ page }) => {
  await page.goto('/');
  await page.keyboard.press('Tab');
  const first = await page.evaluate(() => document.activeElement.className);
  expect(first).toContain('skip-link');
  await expect(page.locator('.skip-link')).toBeVisible();
});

test('accessibilité admin (connexion, liste) axe-core', async ({ page }) => {
  await page.goto('/admin/connexion');
  const res = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
  fs.writeFileSync('axe-admin.json', JSON.stringify(res.violations.map(v => ({ id: v.id, impact: v.impact, n: v.nodes.length })), null, 1));
  expect(res.violations.filter(v => v.impact === 'critical')).toEqual([]);
});
