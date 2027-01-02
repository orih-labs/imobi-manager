import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { AxiosError, AxiosHeaders } from 'axios';
import { apiError, normalizeBlobErrorData } from './client.ts';

describe('normalizeBlobErrorData', () => {
  it('parses application/problem+json blobs into objects', async () => {
    const payload = { title: 'Acesso negado.', status: 403 };
    const blob = new Blob([JSON.stringify(payload)], { type: 'application/problem+json' });

    const result = await normalizeBlobErrorData(blob);

    assert.deepEqual(result, payload);
  });

  it('keeps non-JSON blobs untouched', async () => {
    const blob = new Blob(['%PDF-1.4'], { type: 'application/pdf' });

    const result = await normalizeBlobErrorData(blob);

    assert.equal(result, blob);
  });

  it('keeps malformed JSON blobs untouched', async () => {
    const blob = new Blob(['{invalid'], { type: 'application/json' });

    const result = await normalizeBlobErrorData(blob);

    assert.equal(result, blob);
  });

  it('returns plain objects unchanged', async () => {
    const data = { title: 'Erro' };

    assert.equal(await normalizeBlobErrorData(data), data);
  });
});

describe('apiError', () => {
  it('extracts status, title, and errors from normalized AxiosError', () => {
    const err = new AxiosError('Bad Request', 'ERR_BAD_REQUEST', undefined, undefined, {
      status: 400,
      statusText: 'Bad Request',
      headers: {},
      config: { headers: new AxiosHeaders() },
      data: { title: 'Dados inválidos.', errors: { email: ['Inválido'] } },
    });

    assert.deepEqual(apiError(err), {
      status: 400,
      title: 'Dados inválidos.',
      errors: { email: ['Inválido'] },
    });
  });

  it('falls back to default message for unknown errors', () => {
    assert.deepEqual(apiError(new Error('boom')), {
      status: 500,
      title: 'Ocorreu um erro inesperado.',
    });
  });
});
