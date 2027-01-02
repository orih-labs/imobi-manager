import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { filenameFromResponse } from './endpoints.ts';

describe('filenameFromResponse', () => {
  it('prefers UTF-8 filename* parameter and decodes it', () => {
    const result = filenameFromResponse(
      `attachment; filename="fallback.pdf"; filename*=UTF-8''contrato%20loca%C3%A7%C3%A3o.pdf`,
      'application/pdf',
      'documento-1',
    );

    assert.equal(result, 'contrato locação.pdf');
  });

  it('reads quoted plain filename parameter', () => {
    const result = filenameFromResponse(
      'attachment; filename="comprovante.png"',
      'image/png',
      'documento-2',
    );

    assert.equal(result, 'comprovante.png');
  });

  it('appends MIME extension when filename has no extension', () => {
    assert.equal(filenameFromResponse(undefined, 'application/pdf', 'documento-3'), 'documento-3.pdf');
    assert.equal(filenameFromResponse(undefined, 'image/jpeg; charset=binary', 'documento-4'), 'documento-4.jpg');
    assert.equal(filenameFromResponse(undefined, 'image/webp', 'documento-5'), 'documento-5.webp');
  });

  it('keeps fallback when disposition and MIME are absent or unknown', () => {
    assert.equal(filenameFromResponse(undefined, 'application/octet-stream', 'documento-6'), 'documento-6');
    assert.equal(filenameFromResponse(undefined, undefined, 'documento-7'), 'documento-7');
  });
});
