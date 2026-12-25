'use client';

import { useParams } from 'next/navigation';
import { ActivityAuditViewer } from '@/components/admin/AdminActivityAuditTab';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState } from '@/components/ui/StateViews';

export default function UserActivityPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user } = useAppAuth();

  if (!user) {
    return (
      <EmptyState
        title={isEn ? 'Sign in required' : 'Giriş gerekli'}
        hint={
          isEn
            ? 'Sign in to inspect your session logins, purchases, downloads, and account changes.'
            : 'Oturum açma saatlerinizi, satın alımlarınızı, indirmelerinizi ve hesap değişikliklerinizi görmek için giriş yapın.'
        }
        icon="bi-person-lock"
      />
    );
  }

  return (
    <div className="d-flex flex-column gap-3">
      <div>
        <h1 className="h3 mb-1">{isEn ? 'My Activity & Security Log' : 'Aktivite, Alım & Oturum Geçmişim'}</h1>
        <p className="small mf-muted mb-0">
          {isEn
            ? 'Full history stored in the portable SQLite audit database for your account.'
            : 'Hesabınıza ait oturum girişleri, satın alınan/indirilen modlar ve yaptığınız tüm değişiklikler.'}
        </p>
      </div>
      <ActivityAuditViewer locale={locale} mode="user" />
    </div>
  );
}
