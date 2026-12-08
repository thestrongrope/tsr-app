const test = require('node:test');
const assert = require('node:assert/strict');
const { formatMobile } = require('../mobile');

test('a number with a plus already carries its country code, whatever its length', () => {
  assert.equal(formatMobile('+6591234567'), '6591234567');
  assert.equal(formatMobile('+13125550100'), '13125550100');
  assert.equal(formatMobile('+91 90000-00001'), '919000000001');
});

test('a bare ten-digit number, as typed by hand for a test, is still read as Indian', () => {
  assert.equal(formatMobile('9000000001'), '919000000001');
  assert.equal(formatMobile('09000000001'), '919000000001');
});

test('nothing usable is empty', () => {
  assert.equal(formatMobile(''), '');
  assert.equal(formatMobile(null), '');
});
