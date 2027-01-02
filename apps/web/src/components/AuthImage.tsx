import { useEffect, useState } from 'react';
import { ImoveisApi } from '../api/endpoints';

/** Imagem carregada via axios (Bearer token) — <img src> não envia headers. */
export default function AuthImage({ fotoId, style, alt }: { fotoId: number; style?: React.CSSProperties; alt?: string }) {
  const [estado, setEstado] = useState<{ fotoId: number; url: string | null; erro: boolean }>({
    fotoId,
    url: null,
    erro: false,
  });

  useEffect(() => {
    const controller = new AbortController();
    let objectUrl: string | null = null;
    let ativo = true;
    ImoveisApi.foto(fotoId, controller.signal)
      .then((blob: Blob) => {
        if (!ativo) return;
        objectUrl = URL.createObjectURL(blob);
        setEstado({ fotoId, url: objectUrl, erro: false });
      })
      .catch(() => {
        if (!ativo || controller.signal.aborted) return;
        setEstado({ fotoId, url: null, erro: true });
      });
    return () => {
      ativo = false;
      controller.abort();
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [fotoId]);

  const atual = estado.fotoId === fotoId ? estado : { fotoId, url: null, erro: false };
  if (atual.erro) {
    return <div style={{ ...style, background: '#f0f0f0', display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#999', fontSize: 12 }}>erro ao carregar</div>;
  }
  if (!atual.url) {
    return <div style={{ ...style, background: '#f0f0f0', display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#999', fontSize: 12 }}>carregando…</div>;
  }
  return <img src={atual.url} style={style} alt={alt ?? 'Foto do imóvel'} />;
}
