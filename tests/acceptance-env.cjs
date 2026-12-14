const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');

module.exports = phase => {
  const modules = process.env.SDMS_BROWSER_DEPENDENCIES || path.join(process.env.TEMP, 'sdms-browser-acceptance/node_modules');
  const fixture = JSON.parse(fs.readFileSync(process.env.SDMS_ACCEPTANCE_FIXTURE || path.join(process.env.TEMP, 'sdms-acceptance-fixture.json'), 'utf8'));
  assert.match(fixture.database, /^SDMS_Acceptance_[a-f0-9]+$/);
  const artifacts = path.resolve(process.env.SDMS_E2E_ARTIFACTS || 'docs/verification', `${phase}-ui`);
  return { chromium: require(path.join(modules, 'playwright-core')).chromium, fixture, artifacts,
    base: process.env.SDMS_E2E_BASE_URL || 'http://127.0.0.1:5198' };
};
