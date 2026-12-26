import { defineConfig } from '@playwright/test'

const UI = 'http://localhost:5173'

export default defineConfig({
  testDir: './tests',
  globalSetup: './globalSetup.ts',
  globalTeardown: './globalTeardown.ts',

  // The full contest lifecycle (chaos retries included) can take many minutes.
  timeout: 15 * 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,

  reporter: [
    ['list'],
    ['html', { outputFolder: 'playwright-report', open: 'never' }],
  ],

  use: {
    baseURL: UI,
    browserName: 'firefox',
    headless: true,
    actionTimeout: 15_000,
    navigationTimeout: 60_000,
    trace: 'retain-on-failure',
  },

  outputDir: 'test-results',
})
