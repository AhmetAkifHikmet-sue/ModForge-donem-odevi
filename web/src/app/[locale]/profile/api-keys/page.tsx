'use client';

import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { ApiKeyResponse, CreatedApiKeyResponse } from '@/lib/api/contracts';

export default function ApiKeysPage() {
  const { user, showToast } = useAppAuth();
  const [keys, setKeys] = useState<ApiKeyResponse[]>([]);
  const [name, setName] = useState('');
  const [newPlainKey, setNewPlainKey] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadKeys = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    try {
      const data = await apiFetch<ApiKeyResponse[]>(API_ROUTES.users.apiKeys);
      setKeys(data);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Anahtarlar alınamadı.');
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    if (user) {
      void loadKeys();
    } else {
      setIsLoading(false);
    }
  }, [user, loadKeys]);

  if (!user) {
    return <EmptyState title="Giriş gerekli" hint="Mod Yöneticisi API anahtarı oluşturmak için giriş yapın." icon="bi-key" />;
  }

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!name.trim()) return;
    try {
      const created = await apiFetch<CreatedApiKeyResponse>(API_ROUTES.users.apiKeys, {
        method: 'POST',
        body: JSON.stringify({ name: name.trim(), scopes: ['mods:read', 'files:download'], expiresAtUtc: null }),
      });
      setNewPlainKey(created.plainTextKey);
      setName('');
      await loadKeys();
      showToast('API anahtarı oluşturuldu.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : 'Anahtar oluşturulamadı.', 'danger');
    }
  };

  const handleRevoke = async (id: string) => {
    try {
      await apiFetch(`${API_ROUTES.users.apiKeys}/${id}`, { method: 'DELETE' });
      await loadKeys();
      showToast('Anahtar iptal edildi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : 'İptal edilemedi.', 'danger');
    }
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div>
        <h1 className="h3 mb-1">Mod Yöneticisi API Anahtarları (PAT)</h1>
        <p className="mf-muted small mb-0">Harici mod yöneticilerinin <code>X-Api-Key</code> başlığıyla bağlanması ve <code>nxm://</code> bağlantıları için kullanılır.</p>
      </div>

      <form onSubmit={handleCreate} className="mf-surface p-3 d-flex flex-column flex-sm-row gap-2">
        <label htmlFor="apiKeyName" className="visually-hidden">Anahtar adı</label>
        <input id="apiKeyName" className="form-control" placeholder="Örn: Masaüstü Yöneticisi" value={name} onChange={(e) => setName(e.target.value)} required />
        <button type="submit" className="btn mf-btn-accent flex-shrink-0">Anahtar Oluştur</button>
      </form>

      {newPlainKey && (
        <div className="alert alert-warning mb-0">
          <strong className="d-block mb-1">Bu anahtarı şimdi kopyalayın (tekrar gösterilmez):</strong>
          <code className="text-break">{newPlainKey}</code>
        </div>
      )}

      {error && <ErrorAlert title="Hata" message={error} onRetry={loadKeys} />}
      {isLoading ? (
        <LoadingSkeleton rows={3} variant="list" />
      ) : keys.length === 0 ? (
        <EmptyState title="Henüz API anahtarınız yok" hint="Yukarıdaki formdan yeni bir anahtar oluşturun." icon="bi-key" />
      ) : (
        <div className="d-flex flex-column gap-2">
          {keys.map((key) => (
            <div key={key.id} className="mf-surface p-3 d-flex flex-wrap justify-content-between align-items-center gap-2">
              <div>
                <strong>{key.name}</strong>
                <div className="small mf-muted">Önek: <code>{key.prefix}…</code> • Kapsam: {key.scopes.join(', ')}</div>
              </div>
              {key.isRevoked ? (
                <span className="badge text-bg-secondary">İptal Edildi</span>
              ) : (
                <button type="button" className="btn btn-outline-danger btn-sm" onClick={() => handleRevoke(key.id)}>İptal Et</button>
              )}
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
