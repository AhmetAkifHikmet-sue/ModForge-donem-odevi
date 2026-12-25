'use client';

import Link from 'next/link';
import { useParams, useRouter } from 'next/navigation';
import { useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { AuthResponse } from '@/lib/api/contracts';

export default function RegisterPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const router = useRouter();
  const { setSession, showToast } = useAppAuth();

  const [userName, setUserName] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsLoading(true);
    setError(null);
    try {
      const auth = await apiFetch<AuthResponse>(API_ROUTES.auth.register, {
        method: 'POST',
        skipAuth: true,
        locale,
        body: JSON.stringify({ userName, displayName, email, password, preferredLanguage: locale }),
      });
      setSession(auth);
      showToast('Hesabınız oluşturuldu!');
      router.push(`/${locale}`);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Kayıt başarısız.');
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <div className="row justify-content-center py-4">
      <div className="col-12 col-md-6 col-lg-5">
        <form onSubmit={handleSubmit} className="mf-surface p-4 d-flex flex-column gap-3">
          <h1 className="h4 mb-0">Kayıt Ol</h1>
          {error && <div className="alert alert-danger py-2 mb-0 small" role="alert">{error}</div>}
          <div>
            <label htmlFor="regUserName" className="form-label small">Kullanıcı Adı</label>
            <input id="regUserName" type="text" className="form-control" value={userName} onChange={(e) => setUserName(e.target.value)} required />
          </div>
          <div>
            <label htmlFor="regDisplay" className="form-label small">Görünen Ad</label>
            <input id="regDisplay" type="text" className="form-control" value={displayName} onChange={(e) => setDisplayName(e.target.value)} required />
          </div>
          <div>
            <label htmlFor="regEmail" className="form-label small">E-posta</label>
            <input id="regEmail" type="email" className="form-control" value={email} onChange={(e) => setEmail(e.target.value)} required />
          </div>
          <div>
            <label htmlFor="regPassword" className="form-label small">Şifre (en az 8 karakter, rakam içermeli)</label>
            <input id="regPassword" type="password" className="form-control" value={password} onChange={(e) => setPassword(e.target.value)} minLength={8} required />
          </div>
          <button type="submit" className="btn mf-btn-accent" disabled={isLoading}>
            {isLoading ? 'Oluşturuluyor...' : 'Kayıt Ol'}
          </button>
          <p className="small mf-muted text-center mb-0">
            Zaten üye misin? <Link href={`/${locale}/auth/login`}>Giriş Yap</Link>
          </p>
        </form>
      </div>
    </div>
  );
}
