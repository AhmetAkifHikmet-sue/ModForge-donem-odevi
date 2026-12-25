'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { ApiError, apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { DevDemoAccount, DevDemoAccountsResponse } from '@/lib/api/contracts';

interface DevDemoAccountsCardProps {
  locale: 'tr' | 'en';
  mode: 'standard' | 'admin';
  onFill: (emailOrUserName: string, password: string) => void;
}

export function DevDemoAccountsCard({ locale, mode, onFill }: DevDemoAccountsCardProps) {
  const isEn = locale === 'en';
  const { showToast } = useAppAuth();
  const [data, setData] = useState<DevDemoAccountsResponse | null>(null);

  useEffect(() => {
    let active = true;
    const loadAccounts = async () => {
      try {
        const res = await apiFetch<DevDemoAccountsResponse>(API_ROUTES.auth.devDemoAccounts, {
          skipAuth: true,
          locale,
        });
        if (active) {
          setData(res);
        }
      } catch (err) {
        if (err instanceof ApiError && err.status === 404) {
          return;
        }
        if (active) {
          setData(null);
        }
      }
    };
    void loadAccounts();
    return () => {
      active = false;
    };
  }, [locale]);

  if (!data) {
    return null;
  }

  const primaryList: DevDemoAccount[] = mode === 'admin' ? data.adminAccounts : data.standardAccounts;
  const adminRefList: DevDemoAccount[] = mode === 'standard' ? data.adminAccounts : [];

  if (primaryList.length === 0 && adminRefList.length === 0) {
    return null;
  }

  const handleCopy = async (value: string, label: string) => {
    try {
      await navigator.clipboard.writeText(value);
      showToast(isEn ? `${label} copied.` : `${label} kopyalandı.`, 'info');
    } catch {
      showToast(isEn ? 'Could not access clipboard.' : 'Panoya kopyalanamadı.', 'warning');
    }
  };

  return (
    <section
      className={`mf-surface p-3 mt-3 ${mode === 'admin' ? 'border-warning' : ''}`}
      aria-label={isEn ? 'Development demo login credentials' : 'Geliştirme demo giriş bilgileri'}
    >
      <div className="d-flex align-items-center justify-content-between gap-2 mb-2">
        <h2 className="h6 mb-0 d-flex align-items-center gap-2">
          <i
            className={`bi ${mode === 'admin' ? 'bi-shield-lock-fill text-warning' : 'bi-key-fill text-info'}`}
            aria-hidden="true"
          />
          {isEn ? 'Demo Accounts (Dev Only)' : 'Demo Giriş Bilgileri (Geliştirme)'}
        </h2>
        <span className="badge text-bg-secondary">DEV</span>
      </div>

      <p className="small mf-muted mb-2">
        {isEn
          ? 'Shown only in local Development mode so you can test roles immediately.'
          : 'Yalnızca yerel geliştirme (Development) modunda rolleri hızlı test etmek için gösterilir.'}
      </p>

      <div className="d-flex flex-column gap-2">
        {primaryList.map((acc) => (
          <div
            key={`${acc.role}-${acc.email}`}
            className="rounded p-2 border"
            style={{ borderColor: 'var(--mf-border)', backgroundColor: 'rgba(255, 255, 255, 0.03)' }}
          >
            <div className="d-flex align-items-center justify-content-between gap-2 mb-1">
              <span className={`badge ${acc.role === 'Admin' ? 'text-bg-warning' : acc.role === 'ModAuthor' ? 'text-bg-info' : 'text-bg-primary'}`}>
                {isEn ? acc.labelEn : acc.labelTr}
              </span>
              <button
                type="button"
                className={`btn btn-sm py-0 px-2 ${mode === 'admin' ? 'btn-warning' : 'mf-btn-accent'}`}
                onClick={() => {
                  onFill(acc.email, acc.password);
                  showToast(
                    isEn ? `${acc.labelEn} credentials filled.` : `${acc.labelTr} bilgileri dolduruldu.`,
                    'info'
                  );
                }}
              >
                <i className="bi bi-magic me-1" aria-hidden="true" />
                {isEn ? 'Autofill' : 'Tek Tıkla Doldur'}
              </button>
            </div>
            <div className="small d-flex flex-column gap-1">
              <div className="d-flex align-items-center justify-content-between gap-2">
                <span className="mf-muted">{isEn ? 'Email:' : 'E-posta:'}</span>
                <span className="d-inline-flex align-items-center gap-1">
                  <code>{acc.email}</code>
                  <button
                    type="button"
                    className="btn btn-link btn-sm p-0 text-decoration-none"
                    aria-label={isEn ? `Copy ${acc.email}` : `${acc.email} kopyala`}
                    onClick={() => void handleCopy(acc.email, isEn ? 'Email' : 'E-posta')}
                  >
                    <i className="bi bi-clipboard" aria-hidden="true" />
                  </button>
                </span>
              </div>
              <div className="d-flex align-items-center justify-content-between gap-2">
                <span className="mf-muted">{isEn ? 'Username:' : 'Kullanıcı:'}</span>
                <code>{acc.userName}</code>
              </div>
              <div className="d-flex align-items-center justify-content-between gap-2">
                <span className="mf-muted">{isEn ? 'Password:' : 'Şifre:'}</span>
                <span className="d-inline-flex align-items-center gap-1">
                  <code>{acc.password}</code>
                  <button
                    type="button"
                    className="btn btn-link btn-sm p-0 text-decoration-none"
                    aria-label={isEn ? 'Copy password' : 'Şifreyi kopyala'}
                    onClick={() => void handleCopy(acc.password, isEn ? 'Password' : 'Şifre')}
                  >
                    <i className="bi bi-clipboard" aria-hidden="true" />
                  </button>
                </span>
              </div>
            </div>
          </div>
        ))}

        {adminRefList.map((acc) => (
          <div
            key={`ref-${acc.email}`}
            className="rounded p-2 border border-warning-subtle"
            style={{ backgroundColor: 'rgba(255, 193, 7, 0.06)' }}
          >
            <div className="d-flex align-items-center justify-content-between gap-2 mb-1">
              <span className="badge text-bg-warning">
                <i className="bi bi-shield-lock me-1" aria-hidden="true" />
                {isEn ? acc.labelEn : acc.labelTr}
              </span>
              <Link href={`/${locale}/auth/admin-login`} className="small text-warning text-decoration-none fw-semibold">
                {isEn ? 'Open Admin Portal →' : 'Admin Portalına Git →'}
              </Link>
            </div>
            <div className="small d-flex flex-wrap gap-3">
              <span>
                <span className="mf-muted me-1">{isEn ? 'Email:' : 'E-posta:'}</span>
                <code>{acc.email}</code>
              </span>
              <span>
                <span className="mf-muted me-1">{isEn ? 'Password:' : 'Şifre:'}</span>
                <code>{acc.password}</code>
              </span>
            </div>
            <div className="small mf-muted mt-1">
              {isEn
                ? 'Admin login is only accepted on the isolated Admin Portal.'
                : 'Admin hesabı güvenlik gereği yalnızca izole Admin Portalında kabul edilir.'}
            </div>
          </div>
        ))}
      </div>
    </section>
  );
}
