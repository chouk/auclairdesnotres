// E2E tests (Agent Testeur). Server must be running: see README in 05-rapport-tests.md.
// BASE_URL defaults to the dev server; Chrome system binary is used (no browser download).
const { defineConfig } = require('@playwright/test');
module.exports = defineConfig({
  testDir: './tests',
  timeout: 60_000,
  workers: 1,
  reporter: [['list'], ['json', { outputFile: 'results.json' }]],
  use: {
    baseURL: process.env.BASE_URL || 'http://127.0.0.1:5016',
    launchOptions: { executablePath: process.env.CHROME_PATH || '/usr/bin/google-chrome', args: ['--no-sandbox'] },
    locale: 'fr-CA',
  },
});
