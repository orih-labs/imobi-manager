import assert from 'node:assert/strict';
import { test } from 'node:test';
import { cabecalhoVisitante } from './api.ts';

const com = (headers: Record<string, string>) => new Request('http://site.test/api/leads', { method: 'POST', headers });

test('forwards the last X-Forwarded-For hop set by the ingress', () => {
  assert.deepEqual(cabecalhoVisitante(com({ 'x-forwarded-for': '203.0.113.9, 198.51.100.7' })), {
    'X-Forwarded-For': '198.51.100.7',
  });
});

test('drops malformed hops instead of letting the API reject the whole header', () => {
  assert.deepEqual(cabecalhoVisitante(com({ 'x-forwarded-for': '203.0.113.9, 198.51.100.7:443' })), {});
  assert.deepEqual(cabecalhoVisitante(com({ 'x-forwarded-for': 'not-an-ip' })), {});
});

test('sends nothing when the request has no X-Forwarded-For (API uses the connection IP)', () => {
  assert.deepEqual(cabecalhoVisitante(com({})), {});
  assert.deepEqual(cabecalhoVisitante(com({ 'x-forwarded-for': ' , ' })), {});
});
