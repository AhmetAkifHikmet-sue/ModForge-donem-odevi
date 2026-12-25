'use client';

import Link from 'next/link';
import { useParams, useRouter } from 'next/navigation';
import { useState } from 'react';
import { DevDemoAccountsCard } from '@/components/auth/DevDemoAccountsCard';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { AuthResponse } from '@/lib/api/contracts';

export default function LoginPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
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
      const auth = await apiFetch<AuthResponse>(API_ROUTES.auth.login, {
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
      showToast(`Hoş geldin, ${auth.user.displayName}!`);
      router.push(`/${locale}`);
    } catch (err) {
      const apiStatus = typeof err === 'object' && err !== null && 'status' in err ? (err as { status?: number }).status : undefined;
      if (apiStatus === 403) {
        setError(
          locale === 'en'
            ? 'Admin accounts cannot sign in through the standard portal. Use the Admin Portal.'
            : 'Admin hesapları standart giriş ekranından giriş yapamaz. Lütfen Admin Giriş Portalını kullanın.'
        );
      } else {
        setError(err instanceof Error ? err.message : 'Giriş başarısız.');
      }
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <div className="row justify-content-center py-4">
      <div className="col-12 col-md-6 col-lg-5">
        <form onSubmit={handleSubmit} className="mf-surface p-4 d-flex flex-column gap-3">
          <h1 className="h4 mb-0">Giriş Yap</h1>
          {error && <div className="alert alert-danger py-2 mb-0 small" role="alert">{error}</div>}
          <div>
            <label htmlFor="loginId" className="form-label small">E-posta veya Kullanıcı Adı</label>
            <input id="loginId" type="text" className="form-control" value={emailOrUserName} onChange={(e) => setEmailOrUserName(e.target.value)} required />
          </div>
          <div>
            <label htmlFor="loginPassword" className="form-label small">Şifre</label>
            <input id="loginPassword" type="password" className="form-control" value={password} onChange={(e) => setPassword(e.target.value)} required />
          </div>
          <div>
            <label htmlFor="login2fa" className="form-label small">2FA Kodu (varsa)</label>
            <input id="login2fa" type="text" inputMode="numeric" className="form-control" value={twoFactorCode} onChange={(e) => setTwoFactorCode(e.target.value)} placeholder="6 haneli TOTP" />
          </div>
          <button type="submit" className="btn mf-btn-accent" disabled={isLoading}>
            {isLoading ? 'Giriş yapılıyor...' : 'Giriş Yap'}
          </button>
          <p className="small mf-muted text-center mb-0">
            Hesabın yok mu? <Link href={`/${locale}/auth/register`}>Kayıt Ol</Link>
          </p>
          <div className="border-top pt-2 text-center small" style={{ borderColor: 'var(--mf-border)' }}>
            <Link href={`/${locale}/auth/admin-login`} className="text-warning text-decoration-none">
              <i className="bi bi-shield-lock me-1" aria-hidden="true" />
              {locale === 'en' ? 'Admin Portal Login →' : 'Yönetici (Admin) Giriş Portalı →'}
            </Link>
          </div>
        </form>
        <DevDemoAccountsCard
          locale={locale}
          mode="standard"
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
