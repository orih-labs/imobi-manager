import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import {
  brl,
  competencia,
  contratoStatusColor,
  docStatusColor,
  dt,
  dtHora,
  leadOrigemColor,
  leadStatusColor,
  papeisLabel,
  statusColor,
} from './format.ts';

describe('format helpers', () => {
  it('formats BRL currency and nullish fallback', () => {
    assert.equal(brl(null), '—');
    assert.equal(brl(undefined), '—');
    assert.match(brl(1234.5), /1\.234,50/);
  });

  it('formats ISO dates and competences', () => {
    assert.equal(dt(null), '—');
    assert.equal(dt('2026-05-10'), '10/05/2026');
    assert.equal(dtHora('2026-05-10T14:30:00'), '10/05/2026 14:30');
    assert.equal(competencia('2026-05-01'), '05/2026');
  });

  it('maps role flags to labels', () => {
    assert.equal(papeisLabel(''), '—');
    assert.equal(papeisLabel('proprietario, locatario'), 'Proprietário, Locatário');
    assert.equal(papeisLabel('fiador, custom'), 'Fiador, custom');
  });

  it('maps statuses to chip colors', () => {
    assert.equal(statusColor('pago'), 'success');
    assert.equal(statusColor('atrasado'), 'error');
    assert.equal(docStatusColor('emAnalise'), 'warning');
    assert.equal(contratoStatusColor('ativo'), 'success');
    assert.equal(leadStatusColor('novo'), 'warning');
    assert.equal(leadStatusColor('unknown'), 'default');
    assert.equal(leadOrigemColor('zap'), 'primary');
    assert.equal(leadOrigemColor('unknown'), 'default');
  });
});
