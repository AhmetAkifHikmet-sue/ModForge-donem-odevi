import { EmptyState, ErrorAlert } from '@/components/ui/StateViews';
import { UserProfileActions } from '@/components/users/UserProfileActions';
import { serverApiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type {
  AuthorDonationLinkDto,
  PublicUserSummaryDto,
  UserBadgeDto,
} from '@/lib/api/contracts';
import { getDictionary, isValidLocale } from '@/lib/i18n/dictionaries';
import { getInitials, isSafeHttpUrl } from '@/lib/playerHelpers';

export default async function PublicUserProfilePage({
  params,
}: {
  params: Promise<{ locale: string; userId: string }>;
}) {
  const { locale: rawLocale, userId } = await params;
  const locale = isValidLocale(rawLocale) ? rawLocale : 'tr';
  const dict = getDictionary(locale);
  const isEn = locale === 'en';

  let profile: PublicUserSummaryDto | null = null;
  let badges: UserBadgeDto[] = [];
  let donationLinks: AuthorDonationLinkDto[] = [];
  let loadError: string | null = null;

  try {
    profile = await serverApiFetch<PublicUserSummaryDto>(
      `${API_ROUTES.users.publicProfile}/${encodeURIComponent(userId)}`,
      locale
    );

    const [badgesRes, linksRes] = await Promise.allSettled([
      serverApiFetch<UserBadgeDto[]>(
        `${API_ROUTES.forum}/users/${encodeURIComponent(userId)}/badges`,
        locale
      ),
      serverApiFetch<AuthorDonationLinkDto[]>(
        `${API_ROUTES.donations}/authors/${encodeURIComponent(userId)}/links`,
        locale
      ),
    ]);

    if (badgesRes.status === 'fulfilled' && Array.isArray(badgesRes.value)) {
      badges = badgesRes.value;
    }
    if (linksRes.status === 'fulfilled' && Array.isArray(linksRes.value)) {
      donationLinks = linksRes.value;
    }
  } catch (error) {
    loadError =
      error instanceof Error
        ? error.message
        : isEn
          ? 'User profile not found.'
          : 'Kullanıcı profili bulunamadı.';
  }

  if (loadError || !profile) {
    return (
      <ErrorAlert
        title={dict.common.errorTitle}
        message={loadError ?? (isEn ? 'User not found.' : 'Kullanıcı bulunamadı.')}
      />
    );
  }

  const safeAvatar = profile.avatarUrl && isSafeHttpUrl(profile.avatarUrl) ? profile.avatarUrl : null;
  const safeLinks = donationLinks.filter((link) => isSafeHttpUrl(link.url) && /^https?:\/\//i.test(link.url.trim()));

  return (
    <div className="d-flex flex-column gap-4">
      <section className="mf-hero p-4">
        <div className="d-flex flex-column flex-md-row align-items-md-center justify-content-between gap-4">
          <div className="d-flex align-items-center gap-3 min-w-0">
            {safeAvatar ? (
              <img
                src={safeAvatar}
                alt={profile.displayName}
                className="rounded-circle object-fit-cover flex-shrink-0 border"
                style={{ width: 76, height: 76, borderColor: 'var(--mf-border)' }}
              />
            ) : (
              <span className="mf-avatar-circle fs-3" style={{ width: 76, height: 76 }}>
                {getInitials(profile.displayName)}
              </span>
            )}
            <div className="min-w-0">
              <div className="d-flex flex-wrap align-items-center gap-2 mb-1">
                <h1 className="h3 mb-0 text-truncate">{profile.displayName}</h1>
                {profile.isVerifiedAuthor && (
                  <span className="badge mf-badge-clean">
                    <i className="bi bi-patch-check-fill me-1" aria-hidden="true" />
                    {isEn ? 'Verified Author' : 'Doğrulanmış Yazar'}
                  </span>
                )}
                {profile.isBanned && (
                  <span className="badge text-bg-danger">
                    {isEn ? 'Restricted' : 'Kısıtlı'}
                  </span>
                )}
              </div>
              <div className="small mf-muted mb-2">@{profile.userName}</div>
              <div className="d-flex flex-wrap gap-1">
                {(profile.roles ?? []).map((role) => (
                  <span key={role} className="badge text-bg-secondary">
                    {role}
                  </span>
                ))}
              </div>
            </div>
          </div>

          <UserProfileActions targetUserId={profile.id} locale={locale} />
        </div>
      </section>

      <div className="row g-4">
        <div className="col-12 col-lg-7">
          <section className="mf-surface p-4 h-100 d-flex flex-column gap-3">
            <h2 className="h5 mb-0 d-flex align-items-center gap-2">
              <i className="bi bi-award text-warning" aria-hidden="true" />
              <span>{isEn ? 'Earned Badges' : 'Kazanılan Rozetler'} ({badges.length})</span>
            </h2>
            {badges.length === 0 ? (
              <EmptyState
                title={isEn ? 'No badges yet' : 'Henüz rozet yok'}
                hint={
                  isEn
                    ? 'Badges are earned through community contributions and published mods.'
                    : 'Topluluk katkıları ve yayınlanan modlarla rozet kazanılır.'
                }
                icon="bi-award"
              />
            ) : (
              <div className="row g-2">
                {badges.map((badge) => (
                  <div key={badge.id} className="col-12 col-sm-6">
                    <div className="mf-elevated p-3 d-flex align-items-center gap-2 h-100">
                      <span
                        className="rounded-circle d-inline-flex align-items-center justify-content-center flex-shrink-0"
                        style={{
                          width: 36,
                          height: 36,
                          backgroundColor: 'var(--mf-accent-soft)',
                          color: 'var(--mf-accent)',
                        }}
                      >
                        <i className="bi bi-trophy-fill" aria-hidden="true" />
                      </span>
                      <div className="min-w-0">
                        <div className="fw-semibold small text-truncate">
                          {isEn ? badge.labelEn : badge.labelTr}
                        </div>
                        <div className="small mf-muted text-truncate">{badge.code}</div>
                      </div>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </section>
        </div>

        <div className="col-12 col-lg-5">
          <section className="mf-surface p-4 h-100 d-flex flex-column gap-3">
            <h2 className="h5 mb-0 d-flex align-items-center gap-2">
              <i className="bi bi-cup-hot text-info" aria-hidden="true" />
              <span>{isEn ? 'Support This Creator' : 'Üreticiyi Destekle'}</span>
            </h2>
            {safeLinks.length === 0 ? (
              <p className="small mf-muted mb-0">
                {isEn
                  ? 'This creator has not added any external donation links yet.'
                  : 'Bu üretici henüz harici bağış bağlantısı eklememiş.'}
              </p>
            ) : (
              <div className="d-flex flex-column gap-2">
                {safeLinks.map((link) => (
                  <a
                    key={link.id}
                    href={link.url}
                    target="_blank"
                    rel="noopener noreferrer"
                    className="btn btn-outline-warning d-flex justify-content-between align-items-center"
                  >
                    <span className="fw-semibold">{link.provider}</span>
                    <i className="bi bi-box-arrow-up-right" aria-hidden="true" />
                  </a>
                ))}
              </div>
            )}
          </section>
        </div>
      </div>
    </div>
  );
}
