'use client';

import Link from 'next/link';
import { useParams, useRouter } from 'next/navigation';
import { useState } from 'react';
import { DevDemoAccountsCard } from '@/components/auth/DevDemoAccountsCard';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { AuthResponse } from '@/lib/api/contracts';

export default function AdminLoginPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const router = useRouter();
  const { setSession, showToast } = useAppAuth();

  const [emailOrUserName, setEmailOrUserName] = useState('');
  const [password, setPassword] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsLoading(true);
    setError(null);
    try {
      const auth = await apiFetch<AuthResponse>(API_ROUTES.auth.adminLogin, {
        method: 'POST',
        skipAuth: true,
        locale,
        body: JSON.stringify({
          emailOrUserName,
          password,
          twoFactorCode: twoFactorCode.trim() || null,
        }),
      });
      setSession(auth);
      showToast(
        isEn ? `Welcome back, Admin ${auth.user.displayName}` : `Yönetim paneline hoş geldin, ${auth.user.displayName}`,
        'success'
      );
      router.push(`/${locale}/admin/moderation`);
    } catch (err) {
      setError(
        err instanceof Error
          ? err.message
          : isEn
            ? 'Admin authentication rejected (403).'
            : 'Yönetici doğrulaması reddedildi (403).'
      );
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <div className="row justify-content-center py-4">
      <div className="col-12 col-md-6 col-lg-5">
        <form onSubmit={handleSubmit} className="mf-surface p-4 d-flex flex-column gap-3 border-warning">
          <div className="d-flex align-items-center gap-2">
            <span className="badge text-bg-warning">
              <i className="bi bi-shield-lock-fill me-1" aria-hidden="true" />
              ADMIN
            </span>
            <h1 className="h4 mb-0">{isEn ? 'Isolated Admin Portal' : 'İzole Yönetici Portalı'}</h1>
          </div>

          <div className="alert alert-warning py-2 px-3 small mb-0">
            <i className="bi bi-exclamation-triangle-fill me-1" aria-hidden="true" />
            {isEn
              ? 'Security notice: Standard user login rejects Admin accounts with 403. Every login attempt on this portal is recorded in AuditLogs.'
              : 'Güvenlik Uyarısı: Standart kullanıcı girişi Admin hesaplarını 403 ile reddeder. Bu portaldaki tüm giriş denemeleri AuditLogs tablosuna kaydedilir.'}
          </div>

          {error && (
            <div className="alert alert-danger py-2 mb-0 small" role="alert">
              {error}
            </div>
          )}

          <div>
            <label htmlFor="adminId" className="form-label small">
              {isEn ? 'Admin Email or Username' : 'Admin E-posta veya Kullanıcı Adı'}
            </label>
            <input
              id="adminId"
              type="text"
              className="form-control"
              value={emailOrUserName}
              onChange={(e) => setEmailOrUserName(e.target.value)}
              required
              autoComplete="username"
            />
          </div>
          <div>
            <label htmlFor="adminPassword" className="form-label small">
              {isEn ? 'Password' : 'Şifre'}
            </label>
            <input
              id="adminPassword"
              type="password"
              className="form-control"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              required
              autoComplete="current-password"
            />
          </div>
          <div>
            <label htmlFor="admin2fa" className="form-label small">
              {isEn ? '2FA TOTP Code (if enabled)' : '2FA TOTP Kodu (etkinse)'}
            </label>
            <input
              id="admin2fa"
              type="text"
              inputMode="numeric"
              className="form-control"
              placeholder="6 haneli kod"
              value={twoFactorCode}
              onChange={(e) => setTwoFactorCode(e.target.value)}
            />
          </div>

          <button type="submit" className="btn btn-warning fw-semibold" disabled={isLoading}>
            {isLoading
              ? isEn
                ? 'Verifying...'
                : 'Doğrulanıyor...'
              : isEn
                ? 'Sign In to Admin Portal'
                : 'Yönetici Girişi Yap'}
          </button>

          <p className="small mf-muted text-center mb-0">
            <Link href={`/${locale}/auth/login`}>
              ← {isEn ? 'Back to standard user login' : 'Standart kullanıcı girişine dön'}
            </Link>
          </p>
        </form>
        <DevDemoAccountsCard
          locale={locale}
          mode="admin"
          onFill={(id, pwd) => {
            setEmailOrUserName(id);
            setPassword(pwd);
            setError(null);
          }}
        />
      </div>
    </div>
  );
}
