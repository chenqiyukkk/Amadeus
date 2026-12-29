'use strict';

const { existsSync } = require('node:fs');
const { join } = require('node:path');
const { chromium } = require(process.env.PLAYWRIGHT_CORE || 'playwright-core');

const roots = [process.env.ProgramFiles, process.env['ProgramFiles(x86)'], process.env.LOCALAPPDATA];
const executablePath = process.env.CHROME_PATH || roots.filter(Boolean).flatMap(dir => [
  join(dir, 'Google/Chrome/Application/chrome.exe'),
  join(dir, 'Microsoft/Edge/Application/msedge.exe'),
]).find(existsSync);

module.exports = async function run(test) {
  const browser = await chromium.launch({ headless: true, executablePath });
  try { await test(browser); }
  finally { await browser.close(); }
};
