import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { isRouteActive } from './routeMatch.ts';

describe('isRouteActive', () => {
  it('matches root only on exact path', () => {
    assert.equal(isRouteActive('/', '/'), true);
    assert.equal(isRouteActive('/pessoas', '/'), false);
  });

  it('matches parent and child routes without false prefix matches', () => {
    assert.equal(isRouteActive('/pessoas', '/pessoas'), true);
    assert.equal(isRouteActive('/pessoas/42', '/pessoas'), true);
    assert.equal(isRouteActive('/contratos/novo', '/contratos'), true);
    assert.equal(isRouteActive('/pessoas-extra', '/pessoas'), false);
  });
});
