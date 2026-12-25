'use client';

import { useParams } from 'next/navigation';
import { useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { UserProfile } from '@/lib/api/contracts';

export default function ProfileSettingsPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, updateUser, showToast } = useAppAuth();

  const [displayName, setDisplayName] = useState('');
  const [bio, setBio] = useState('');
  const [preferredLanguage, setPreferredLanguage] = useState('tr');
  const [showAdultContent, setShowAdultContent] = useState(false);
  const [twoFactorSecret, setTwoFactorSecret] = useState<string | null>(null);
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);

  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [pwdError, setPwdError] = useState<string | null>(null);
  const [isChangingPassword, setIsChangingPassword] = useState(false);

  useEffect(() => {
    if (!user) return;
    setDisplayName(user.displayName);
    setBio(user.bio ?? '');
    setPreferredLanguage(user.preferredLanguage);
    setShowAdultContent(user.showAdultContent);
  }, [user]);

  if (!user) {
    return (
      <EmptyState
        title={isEn ? 'Sign in required' : 'Giriş gerekli'}
        hint={isEn ? 'Sign in to manage profile settings.' : 'Profil ayarlarını düzenlemek için giriş yapın.'}
        icon="bi-person-lock"
      />
    );
  }

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsSaving(true);
    setError(null);
    try {
      const updated = await apiFetch<UserProfile>(API_ROUTES.users.me, {
        method: 'PUT',
        locale,
        body: JSON.stringify({
          displayName,
          bio,
          avatarUrl: user.avatarUrl ?? null,
          preferredLanguage,
          showAdultContent,
        }),
      });
      updateUser(updated);
      showToast(isEn ? 'Profile settings saved.' : 'Profil ayarları kaydedildi.');
    } catch (err) {
      setError(err instanceof Error ? err.message : isEn ? 'Could not save.' : 'Kaydedilemedi.');
    } finally {
      setIsSaving(false);
    }
  };

  const handleSetup2FA = async () => {
    try {
      const res = await apiFetch<{ secretKey: string; otpAuthUri: string }>(API_ROUTES.users.twoFactorSetup, {
        method: 'POST',
        locale,
      });
      setTwoFactorSecret(res.secretKey);
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Could not start 2FA setup.' : '2FA başlatılamadı.', 'danger');
    }
  };

  const handleVerify2FA = async () => {
    try {
      await apiFetch(API_ROUTES.users.twoFactorVerify, {
        method: 'POST',
        locale,
        body: JSON.stringify({ code: twoFactorCode }),
      });
      updateUser({ ...user, isTwoFactorEnabled: true });
      setTwoFactorSecret(null);
      setTwoFactorCode('');
      showToast(isEn ? '2FA enabled.' : '2FA etkinleştirildi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Invalid code.' : 'Kod geçersiz.', 'danger');
    }
  };

  const handleChangePassword = async (e: React.FormEvent) => {
    e.preventDefault();
    setPwdError(null);
    if (newPassword.length < 8) {
      setPwdError(isEn ? 'New password must be at least 8 characters.' : 'Yeni şifre en az 8 karakter olmalıdır.');
      return;
    }
    if (newPassword !== confirmPassword) {
      setPwdError(isEn ? 'New passwords do not match.' : 'Yeni şifreler eşleşmiyor.');
      return;
    }
    setIsChangingPassword(true);
    try {
      await apiFetch(API_ROUTES.users.changePassword, {
        method: 'POST',
        locale,
        body: JSON.stringify({ currentPassword, newPassword }),
      });
      setCurrentPassword('');
      setNewPassword('');
      setConfirmPassword('');
      showToast(isEn ? 'Password updated successfully.' : 'Şifreniz başarıyla güncellendi.', 'success');
    } catch (err) {
      setPwdError(err instanceof Error ? err.message : isEn ? 'Password change failed.' : 'Şifre değiştirilemedi.');
    } finally {
      setIsChangingPassword(false);
    }
  };

  return (
    <div className="row g-4">
      <div className="col-12 col-lg-7">
        <form onSubmit={handleSave} className="mf-surface p-4 d-flex flex-column gap-3">
          <h1 className="h4 mb-0">{isEn ? 'Profile Settings' : 'Profil Ayarları'}</h1>
          {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} />}
          <div>
            <label htmlFor="profName" className="form-label small">{isEn ? 'Display Name' : 'Görünen Ad'}</label>
            <input id="profName" className="form-control" value={displayName} onChange={(e) => setDisplayName(e.target.value)} required />
          </div>
          <div>
            <label htmlFor="profBio" className="form-label small">{isEn ? 'Bio' : 'Hakkında'}</label>
            <textarea id="profBio" className="form-control" rows={3} value={bio} onChange={(e) => setBio(e.target.value)} />
          </div>
          <div>
            <label htmlFor="profLang" className="form-label small">{isEn ? 'Preferred Language' : 'Varsayılan Dil'}</label>
            <select id="profLang" className="form-select" value={preferredLanguage} onChange={(e) => setPreferredLanguage(e.target.value)}>
              <option value="tr">Türkçe</option>
              <option value="en">English</option>
            </select>
          </div>
          <div className="form-check form-switch">
            <input id="profNsfw" type="checkbox" className="form-check-input" checked={showAdultContent} onChange={(e) => setShowAdultContent(e.target.checked)} />
            <label htmlFor="profNsfw" className="form-check-label small">{isEn ? 'Show 18+ / NSFW content' : '18+ / NSFW içerikleri göster'}</label>
          </div>
          <button type="submit" className="btn mf-btn-accent align-self-start" disabled={isSaving}>
            {isSaving ? (isEn ? 'Saving...' : 'Kaydediliyor...') : isEn ? 'Save' : 'Kaydet'}
          </button>
        </form>
      </div>

      <div className="col-12 col-lg-5 d-flex flex-column gap-4">
        <div className="mf-surface p-4 d-flex flex-column gap-3">
          <h2 className="h5 mb-0">{isEn ? 'Two-Factor Authentication (2FA)' : 'İki Adımlı Doğrulama (2FA)'}</h2>
          <p className="small mf-muted mb-0">
            {isEn ? 'Status:' : 'Durum:'}{' '}
            <span className={`badge ${user.isTwoFactorEnabled ? 'mf-badge-clean' : 'text-bg-secondary'}`}>
              {user.isTwoFactorEnabled ? (isEn ? 'Enabled' : 'Etkin') : isEn ? 'Off' : 'Kapalı'}
            </span>
          </p>
          {!twoFactorSecret ? (
            <button type="button" className="btn btn-outline-warning btn-sm align-self-start" onClick={() => void handleSetup2FA()}>
              {isEn ? 'Setup TOTP 2FA' : 'TOTP 2FA Kur'}
            </button>
          ) : (
            <div className="mf-elevated p-3 d-flex flex-column gap-2">
              <div className="small">{isEn ? 'Add this secret to your authenticator app:' : 'Doğrulayıcı uygulamanıza şu anahtarı ekleyin:'}</div>
              <code className="text-break">{twoFactorSecret}</code>
              <label htmlFor="twoFactorCode" className="visually-hidden">2FA code</label>
              <input id="twoFactorCode" className="form-control form-control-sm" placeholder="6 haneli kod" value={twoFactorCode} onChange={(e) => setTwoFactorCode(e.target.value)} />
              <button type="button" className="btn mf-btn-accent btn-sm" onClick={() => void handleVerify2FA()}>
                {isEn ? 'Verify & Enable' : 'Doğrula ve Etkinleştir'}
              </button>
            </div>
          )}
        </div>

        <form onSubmit={handleChangePassword} className="mf-surface p-4 d-flex flex-column gap-3">
          <h2 className="h5 mb-0">
            <i className="bi bi-key me-2 text-warning" aria-hidden="true" />
            {isEn ? 'Change Password' : 'Şifre Değiştir'}
          </h2>
          {pwdError && <div className="alert alert-danger py-2 small mb-0" role="alert">{pwdError}</div>}
          <div>
            <label htmlFor="curPwd" className="form-label small">{isEn ? 'Current Password' : 'Mevcut Şifre'}</label>
            <input
              id="curPwd"
              type="password"
              className="form-control form-control-sm"
              value={currentPassword}
              onChange={(e) => setCurrentPassword(e.target.value)}
              required
              autoComplete="current-password"
            />
          </div>
          <div>
            <label htmlFor="newPwd" className="form-label small">{isEn ? 'New Password' : 'Yeni Şifre'}</label>
            <input
              id="newPwd"
              type="password"
              className="form-control form-control-sm"
              value={newPassword}
              onChange={(e) => setNewPassword(e.target.value)}
              minLength={8}
              required
              autoComplete="new-password"
            />
          </div>
          <div>
            <label htmlFor="confirmPwd" className="form-label small">{isEn ? 'Confirm New Password' : 'Yeni Şifre (Tekrar)'}</label>
            <input
              id="confirmPwd"
              type="password"
              className="form-control form-control-sm"
              value={confirmPassword}
              onChange={(e) => setConfirmPassword(e.target.value)}
              minLength={8}
              required
              autoComplete="new-password"
            />
          </div>
          <button type="submit" className="btn mf-btn-accent btn-sm align-self-start" disabled={isChangingPassword}>
            {isChangingPassword
              ? isEn
                ? 'Updating...'
                : 'Güncelleniyor...'
              : isEn
                ? 'Update Password'
                : 'Şifreyi Güncelle'}
          </button>
        </form>
      </div>
    </div>
  );
}
