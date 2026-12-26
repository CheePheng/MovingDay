// Visits the page like somebody who plays the whole story, on a computer and on a phone: node visit.mjs <address> [commit]
// With a commit it waits until that version is online. It ends with 1 if anything doesn't work.
import assert from 'node:assert/strict';
import { chromium } from 'playwright-core';

const [address, commit] = process.argv.slice(2);

if (commit) {
  for (let tries = 0; ; tries++) {
    const online = await fetch(`${address}results.json?${commit}${tries}`).then(answer => answer.json()).catch(() => ({}));
    if (online.commit === commit) break;
    assert(tries < 60, `After five minutes ${address} still shows ${online.commit}`);
    await new Promise(done => setTimeout(done, 5000));
  }
}

const browser = await chromium.launch({ channel: process.env.BROWSER ?? 'chrome' });
for (const [device, width, height] of [['computer', 1440, 900], ['phone', 390, 844]]) {
  const page = await browser.newPage({ viewport: { width, height } });
  const errors = [];
  page.on('console', message => message.type() === 'error' && errors.push(message.text()));
  page.on('pageerror', error => errors.push(String(error)));
  const fits = async what => assert.equal(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth), 0, `${what} is wider than the ${device}`);
  const says = (text, timeout = 60_000) => page.locator('.head h2', { hasText: text }).waitFor({ timeout });

  // The query gets around old copies on the way.
  await page.goto(`${address}?${commit ?? ''}`);
  await page.locator('.start:not(.loading)').click();
  await says(/^\d+ of 312 have moved/);
  await page.waitForTimeout(3000);
  await page.locator('.plug').click();
  await says('The lights are out');
  await page.locator('.head .go').click();
  await says(/wait for you/);
  const questions = page.locator('.decisions fieldset:not(.answered)');
  await questions.first().waitFor();
  while (await questions.count() > 0) await questions.first().locator('button').first().click();
  await page.locator('.head .go').click();
  await says('Everything is there');
  await page.locator('.head .go').click();
  await says('Found 10 of 10');
  for (const crate of await page.locator('.crates .crate.damaged').all()) {
    await crate.click();
    await fits(await page.locator('.notes-title').innerText());
  }
  await page.locator('.head .go').click();
  await says('Everything is there');

  for (const tab of ['#/results', '#/how']) {
    await page.locator(`nav a[href="${tab}"]`).click();
    await page.locator('main h2').first().waitFor();
    await fits(tab);
  }
  assert.deepEqual(errors, [], `on the ${device}`);
  console.log(`The whole story works on the ${device}.`);
  await page.close();
}
await browser.close();
