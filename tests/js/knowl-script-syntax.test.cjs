const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

// Parse the actual classic scripts served by each UI, including catalogs not loaded by the DOM stubs.
for (const project of ['KnOwl.WebUI.Shell', 'KnOwl.ControlPlane.WebUI', 'KnOwl.Runtime.WebUI']) {
  const directory = path.join(__dirname, '../../src', project, 'wwwroot/js');
  for (const file of fs.readdirSync(directory).filter(name => name.endsWith('.js'))) {
    test(`${project}/${file} is valid browser JavaScript`, () => {
      assert.doesNotThrow(() => new vm.Script(fs.readFileSync(path.join(directory, file), 'utf8'), { filename: file }));
    });
  }
}
