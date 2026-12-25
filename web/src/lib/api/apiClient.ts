import { API_BASE_URL, API_ROUTES, STORAGE_KEYS } from './constants';
import type { AuthResponse, ProblemDetails } from './contracts';

export class ApiError extends Error {
  public readonly status: number;
  public readonly code: string;

  constructor(status: number, code: string, message: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
  }
}

interface RequestOptions extends RequestInit {
  locale?: string;
  skipAuth?: boolean;
}

export function getStoredAccessToken(): string | null {
  if (typeof window === 'undefined') return null;
  return window.localStorage.getItem(STORAGE_KEYS.accessToken);
}

let activeRefreshPromise: Promise<string | null> | null = null;

function clearStoredSessionTokens(): void {
  if (typeof window === 'undefined') return;
  window.localStorage.removeItem(STORAGE_KEYS.accessToken);
  window.localStorage.removeItem(STORAGE_KEYS.refreshToken);
  window.localStorage.removeItem(STORAGE_KEYS.user);
  window.dispatchEvent(new CustomEvent('mf:auth-expired'));
}

async function refreshAccessToken(locale: string): Promise<string | null> {
  if (typeof window === 'undefined') return null;
  if (activeRefreshPromise) {
    return activeRefreshPromise;
  }

  activeRefreshPromise = (async () => {
    const refreshToken = window.localStorage.getItem(STORAGE_KEYS.refreshToken);
    if (!refreshToken) {
      clearStoredSessionTokens();
      return null;
    }

    try {
      const response = await fetch(`${API_BASE_URL}${API_ROUTES.auth.refresh}`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          'Accept-Language': locale,
        },
        body: JSON.stringify({ refreshToken }),
        cache: 'no-store',
      });

      if (!response.ok) {
        clearStoredSessionTokens();
        return null;
      }

      const auth = (await response.json()) as AuthResponse;
      if (!auth?.accessToken || !auth?.refreshToken) {
        clearStoredSessionTokens();
        return null;
      }

      window.localStorage.setItem(STORAGE_KEYS.accessToken, auth.accessToken);
      window.localStorage.setItem(STORAGE_KEYS.refreshToken, auth.refreshToken);
      if (auth.user) {
        window.localStorage.setItem(STORAGE_KEYS.user, JSON.stringify(auth.user));
      }
      window.dispatchEvent(new CustomEvent('mf:auth-updated', { detail: auth }));
      return auth.accessToken;
    } catch {
      return null;
    } finally {
      activeRefreshPromise = null;
    }
  })();

  return activeRefreshPromise;
}

export async function apiFetch<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { locale = 'tr', skipAuth = false, headers: rawHeaders, ...rest } = options;
  const headers = new Headers(rawHeaders);

  if (!headers.has('Accept-Language')) {
    headers.set('Accept-Language', locale);
  }

  if (
    rest.body &&
    !(rest.body instanceof FormData) &&
    !(rest.body instanceof Blob) &&
    !(rest.body instanceof ArrayBuffer) &&
    !headers.has('Content-Type')
  ) {
    headers.set('Content-Type', 'application/json');
  }

  if (!skipAuth) {
    const token = getStoredAccessToken();
    if (token && !headers.has('Authorization')) {
      headers.set('Authorization', `Bearer ${token}`);
    }
  }

  const url = path.startsWith('http') ? path : `${API_BASE_URL}${path}`;
  let response = await fetch(url, { ...rest, headers, cache: 'no-store' });

  const isAuthEndpoint =
    path.includes('/auth/login') ||
    path.includes('/auth/register') ||
    path.includes('/auth/refresh') ||
    path.includes('/admin/auth/login');

  if (response.status === 401 && !skipAuth && !isAuthEndpoint && typeof window !== 'undefined') {
    const nextToken = await refreshAccessToken(locale);
    if (nextToken) {
      const retryHeaders = new Headers(headers);
      retryHeaders.set('Authorization', `Bearer ${nextToken}`);
      response = await fetch(url, { ...rest, headers: retryHeaders, cache: 'no-store' });
    } else {
      throw new ApiError(
        401,
        'AUTH_EXPIRED',
        locale === 'en'
          ? 'Your session has expired. Please sign in again.'
          : 'Oturum süreniz doldu. Lütfen tekrar giriş yapın.'
      );
    }
  }

  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as ProblemDetails | null;
    if (response.status === 401 && !skipAuth && !isAuthEndpoint && typeof window !== 'undefined') {
      clearStoredSessionTokens();
    }
    throw new ApiError(
      response.status,
      problem?.title ?? `HTTP_${response.status}`,
      problem?.detail ?? problem?.title ?? `İstek başarısız oldu (${response.status}).`
    );
  }

  if (response.status === 204) {
    return undefined as T;
  }

  const contentType = response.headers.get('content-type') ?? '';
  if (!contentType.includes('application/json')) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export async function serverApiFetch<T>(path: string, locale: string = 'tr'): Promise<T> {
  const url = path.startsWith('http') ? path : `${API_BASE_URL}${path}`;
  const response = await fetch(url, {
    headers: { 'Accept-Language': locale },
    cache: 'no-store',
  });

  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as ProblemDetails | null;
    throw new ApiError(
      response.status,
      problem?.title ?? `HTTP_${response.status}`,
      problem?.detail ?? `Request failed (${response.status}).`
    );
  }

  return (await response.json()) as T;
}

export function formatBytes(bytes: number): string {
  if (bytes <= 0) return '0 B';
  const units = ['B', 'KB', 'MB', 'GB'];
  const index = Math.min(Math.floor(Math.log(bytes) / Math.log(1024)), units.length - 1);
  return `${(bytes / Math.pow(1024, index)).toFixed(index === 0 ? 0 : 1)} ${units[index]}`;
}

export function formatCompactNumber(value: number): string {
  if (value >= 1_000_000) return `${(value / 1_000_000).toFixed(1)}M`;
  if (value >= 1_000) return `${(value / 1_000).toFixed(1)}K`;
  return String(value);
}

export { formatPrice, passesLuhn, detectCardBrand, formatCardNumber, uuidv4 } from '../commerce';
