import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError, apiFetch } from '../src/lib/api/apiClient';
import { STORAGE_KEYS } from '../src/lib/api/constants';

describe('apiClient automatic refresh token flow', () => {
  const storage = new Map<string, string>();
  const dispatched: string[] = [];

  beforeEach(() => {
    storage.clear();
    dispatched.length = 0;
    vi.stubGlobal('window', {
      localStorage: {
        getItem: (k: string) => storage.get(k) ?? null,
        setItem: (k: string, v: string) => {
          storage.set(k, v);
        },
        removeItem: (k: string) => {
          storage.delete(k);
        },
      },
      dispatchEvent: (ev: Event) => {
        dispatched.push(ev.type);
        return true;
      },
    });
    vi.stubGlobal('CustomEvent', class CustomEvent {
      type: string;
      detail: unknown;
      constructor(type: string, init?: { detail?: unknown }) {
        this.type = type;
        this.detail = init?.detail;
      }
    });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('refreshes expired JWT token once and retries request on 401', async () => {
    storage.set(STORAGE_KEYS.accessToken, 'expired-jwt');
    storage.set(STORAGE_KEYS.refreshToken, 'valid-refresh');

    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(
        new Response(
          JSON.stringify({
            accessToken: 'fresh-jwt',
            refreshToken: 'fresh-refresh',
            user: { id: 'u1', email: 'player@modforge.local' },
          }),
          { status: 200, headers: { 'content-type': 'application/json' } }
        )
      )
      .mockResolvedValueOnce(
        new Response(JSON.stringify({ ok: true }), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        })
      );

    vi.stubGlobal('fetch', fetchMock);

    const res = await apiFetch<{ ok: boolean }>('/api/v1/checkout/pay', { method: 'POST', body: '{}' });
    expect(res.ok).toBe(true);
    expect(fetchMock).toHaveBeenCalledTimes(3);
    expect(storage.get(STORAGE_KEYS.accessToken)).toBe('fresh-jwt');
    expect(storage.get(STORAGE_KEYS.refreshToken)).toBe('fresh-refresh');
    expect(dispatched).toContain('mf:auth-updated');
  });

  it('clears stale session and throws clear 401 error when refresh fails', async () => {
    storage.set(STORAGE_KEYS.accessToken, 'expired-jwt');
    storage.set(STORAGE_KEYS.refreshToken, 'dead-refresh');

    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(null, { status: 401 }));

    vi.stubGlobal('fetch', fetchMock);

    await expect(apiFetch('/api/v1/checkout/pay', { method: 'POST', body: '{}', locale: 'tr' })).rejects.toThrow(
      ApiError
    );
    expect(storage.has(STORAGE_KEYS.accessToken)).toBe(false);
    expect(storage.has(STORAGE_KEYS.refreshToken)).toBe(false);
    expect(dispatched).toContain('mf:auth-expired');
  });
});
