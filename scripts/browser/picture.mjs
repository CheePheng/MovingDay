// Takes a picture of the lab's dashboard: node picture.mjs <from> <to> <file>, with the times in milliseconds.
import { chromium } from 'playwright-core';

const [from, to, file] = process.argv.slice(2);
const browser = await chromium.launch({ channel: process.env.BROWSER ?? 'chrome' });
const page = await browser.newPage({ viewport: { width: 1440, height: 1130 } });
await page.goto(`${process.env.GRAFANA ?? 'http://127.0.0.1:3000'}/d/moving-day?kiosk&from=${from}&to=${to}&refresh=&_dash.hideTimePicker=true`);
await page.locator('[data-testid="data-testid Panel header Log"], canvas').first().waitFor();
await page.waitForLoadState('networkidle');
await page.waitForTimeout(2000); // the curves are drawn after their data has arrived
await page.screenshot({ path: file });
await browser.close();
