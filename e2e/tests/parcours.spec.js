// Parcours utilisateurs U1 à U5 du concept (01-concept.md §9).
const { test, expect } = require('@playwright/test');
const ADMIN_EMAIL = process.env.ADMIN_EMAIL || 'admin@chouk.test';
const ADMIN_PASSWORD = process.env.ADMIN_PASSWORD || 'TestPassw0rd-Long!';
const path = require('path');
const fs = require('fs');

test.describe.configure({ mode: 'serial' });

test('U4 navigation FR/EN : le sélecteur conserve la page (accueil, catégorie, histoire, tarifs)', async ({ page }) => {
  await page.goto('/');
  await expect(page.locator('html')).toHaveAttribute('lang', 'fr-CA');
  const pairs = [['/', '/en'], ['/tarifs', '/en/pricing'], ['/seances/couple', '/en/sessions/couple'],
    ['/seances/famille/dimanche-matin-a-la-maison', '/en/sessions/family/sunday-morning-at-home'], ['/faq', '/en/faq']];
  for (const [fr, en] of pairs) {
    await page.goto(fr);
    await page.locator('header a.lang-switch__link').first().click();
    await expect(page).toHaveURL(new RegExp(en.replace(/\//g, '\\/') + '$'));
    await expect(page.locator('html')).toHaveAttribute('lang', 'en-CA');
    await page.locator('header a.lang-switch__link').first().click();
    await expect(page).toHaveURL(new RegExp((fr === '/' ? '127.0.0.1:5016/' : fr).replace(/\//g, '\\/') + '$'));
  }
});

test('Menu plein écran : ouverture, Échap ferme et rend le focus', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/');
  const toggle = page.locator('button.menu-toggle');
  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await page.keyboard.press('Escape');
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await expect(toggle).toBeFocused();
});

test('U1 Accueil → portfolio → histoire → tarifs → formulaire → merci (FR, mobile)', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/');
  await page.goto('/seances');
  await page.locator('a[href="/seances/couple"]').first().click();
  await expect(page).toHaveURL(/\/seances\/couple$/);
  await page.locator('a.story-card__link').first().click();
  await expect(page).toHaveURL(/\/seances\/couple\/.+/);
  await expect(page.locator('h1')).toContainText(/./);
  expect(await page.locator('main img').count()).toBeGreaterThan(2);
  await page.goto('/tarifs');
  await expect(page.locator('main')).toContainText('$');
  await page.goto('/reserver');
  await page.fill('#f-fullName', 'Maude Tremblay');
  await page.fill('#f-email', 'maude.e2e@example.com');
  await page.check('#f-sessionType-family', { force: true });
  await page.fill('#f-preferredPeriod', 'Juin 2027, flexible');
  await page.check('#f-preferredMoment-weekend', { force: true });
  await page.fill('#f-message', 'Des photos naturelles de nos deux enfants.');
  await page.check('#f-consent', { force: true });
  await page.waitForTimeout(3500); // jeton de temps anti-pourriel (3 s minimum)
  await page.click('button.btn-submit');
  await expect(page).toHaveURL(/\/reserver\/merci$/);
  await expect(page.locator('main')).toContainText('48');
});

test('Formulaire : erreurs de validation accessibles (focus sur le résumé, aria-invalid)', async ({ page }) => {
  await page.goto('/reserver');
  // Contourne la validation HTML5 pour tester la validation serveur.
  await page.evaluate(() => document.querySelector('form.booking, form[method="post"]:not([action*="deconnexion"])') && document.querySelectorAll('form').forEach(f => f.noValidate = true));
  await page.fill('#f-email', 'pas-un-courriel');
  await page.waitForTimeout(3500);
  await page.click('button.btn-submit');
  await expect(page.locator('[aria-invalid="true"]').first()).toBeVisible();
  const focused = await page.evaluate(() => document.activeElement && (document.activeElement.className + ' ' + document.activeElement.tagName));
  expect(focused).toMatch(/summary|error|H2|DIV|SECTION/i);
});

test('U2 Catégorie → bouton Réserver une séance famille → type pré-sélectionné', async ({ page }) => {
  await page.goto('/seances/famille');
  await page.locator('main a.cta[href*="type=famille"]').first().click();
  await expect(page.locator('#f-sessionType-family')).toBeChecked();
  await page.goto('/en/sessions/artistic-portrait');
  await page.locator('main a.cta[href*="type="]').first().click();
  await expect(page.locator('#f-sessionType-portrait')).toBeChecked();
});

test('U3 Visiteur hésitant : accueil → à propos → expérience → FAQ → contact', async ({ page }) => {
  for (const p of ['/', '/a-propos', '/experience', '/faq', '/reserver']) {
    const r = await page.goto(p);
    expect(r.status(), p).toBe(200);
  }
  await page.goto('/faq');
  const first = page.locator('details').first();
  await first.locator('summary').click();
  await expect(first).toHaveAttribute('open', '');
  expect(await page.locator('details').count()).toBeGreaterThanOrEqual(8);
});

test('U4 Formulaire en anglais → page merci anglaise', async ({ page }) => {
  await page.goto('/en/book');
  await page.fill('#f-fullName', 'Karim Haddad');
  await page.fill('#f-email', 'karim.e2e@example.com');
  await page.check('#f-sessionType-couple', { force: true });
  await page.fill('#f-preferredPeriod', 'Spring 2027');
  await page.fill('#f-message', 'An anniversary session for the two of us.');
  await page.check('#f-consent', { force: true });
  await page.waitForTimeout(3500);
  await page.click('button.btn-submit');
  await expect(page).toHaveURL(/\/en\/book\/thank-you$/);
  await expect(page.locator('html')).toHaveAttribute('lang', 'en-CA');
});

test('U5 Admin : accès refusé sans connexion, connexion, demande → statut + note', async ({ page }) => {
  await page.goto('/admin/demandes');
  await expect(page).toHaveURL(/\/admin\/connexion/);
  await page.fill('#email', ADMIN_EMAIL);
  await page.fill('#password', ADMIN_PASSWORD);
  await page.locator('form button[type="submit"]').first().click();
  await expect(page).toHaveURL(/\/admin\/demandes/);
  await expect(page.locator('main')).toContainText('Karim Haddad');
  await page.locator('a', { hasText: 'Maude Tremblay' }).first().click();
  await page.selectOption('select[name="status"]', 'in_progress');
  await page.fill('textarea[name="notes"]', 'Appel prévu jeudi soir');
  await page.locator('form:has(select[name="status"]) button[type="submit"]').click();
  await expect(page.locator('body')).toContainText('Modifications enregistrées');
  await expect(page.locator('textarea[name="notes"]')).toHaveValue('Appel prévu jeudi soir');
  await page.screenshot({ path: '../../livrables/captures/admin-demande.png', fullPage: true });
});

test('U5 Admin : créer une histoire, téléverser une image, publication bloquée puis réussie, visible FR/EN', async ({ page }) => {
  await page.goto('/admin/connexion');
  await page.fill('#email', ADMIN_EMAIL);
  await page.fill('#password', ADMIN_PASSWORD);
  await page.locator('form button[type="submit"]').first().click();
  await page.goto('/admin/histoires/ajouter');
  await page.selectOption('select[name="category"]', 'portrait');
  const stamp = Date.now().toString().slice(-6);
  await page.fill('input[name="titleFr"]', `Portrait au Mile End ${stamp}`);
  await page.fill('input[name="titleEn"]', `Portrait in Mile End ${stamp}`);
  await page.fill('textarea[name="bodyFr"]', 'Une fin de journée dans l’atelier de Sofia.');
  await page.fill('textarea[name="bodyEn"]', 'Late afternoon in Sofia’s studio.');
  await page.fill('input[name="location"]', 'Mile End');
  await page.fill('input[name="consentOn"]', '2026-11-20');
  await page.locator('form:has(input[name="titleFr"]) button[type="submit"]').first().click();
  await expect(page).toHaveURL(/\/admin\/histoires\/\d+\/modifier/);
  const fixture = path.join(__dirname, '..', 'fixtures', 'photo.jpg');
  await page.setInputFiles('input[name="files"]', fixture);
  await page.locator('form:has(input[name="files"]) button[type="submit"]').click();
  await expect(page.locator('body')).toContainText('1 image(s) importée(s)');
  await page.locator('form[action$="/publier"] button').click();
  await expect(page.locator('body')).toContainText('Publication impossible');
  await page.locator('input[name^="altFr-"]').first().fill('Sofia devant une fenêtre');
  await page.locator('input[name^="altEn-"]').first().fill('Sofia by a window');
  await page.locator('button[type="submit"]', { hasText: 'Enregistrer tous les textes' }).first().click();
  await page.locator('form[action$="/publier"] button').click();
  await expect(page.locator('body')).toContainText('Histoire publiée');
  await page.screenshot({ path: '../../livrables/captures/admin-histoire-publiee.png', fullPage: true });
  await page.goto(`/seances/portrait-artistique/portrait-au-mile-end-${stamp}`);
  await expect(page.locator('h1')).toContainText('Portrait au Mile End');
  await expect(page.locator('main img[alt="Sofia devant une fenêtre"]')).toHaveCount(1);
  await page.locator('header a.lang-switch__link').first().click();
  await expect(page).toHaveURL(new RegExp(`/en/sessions/artistic-portrait/portrait-in-mile-end-${stamp}$`));
  await expect(page.locator('main img[alt="Sofia by a window"]')).toHaveCount(1);
});
