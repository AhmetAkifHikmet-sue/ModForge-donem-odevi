'use client';

import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { useEffect, useState } from 'react';
import { useAppAuth, useCart, useRealtime } from '@/components/providers/AppProviders';
import { QuickSearchModal } from '@/components/search/QuickSearchModal';
import { STORAGE_KEYS } from '@/lib/api/constants';
import type { Dictionary, Locale } from '@/lib/i18n/dictionaries';

interface NavbarProps {
  locale: Locale;
  dict: Dictionary;
}

export function Navbar({ locale, dict }: NavbarProps) {
  const pathname = usePathname();
  const { user, clearSession } = useAppAuth();
  const { items: cartItems, openCart } = useCart();
  const { unreadNotificationCount, recentNotifications, markAllNotificationsRead } = useRealtime();
  const [theme, setTheme] = useState<'dark' | 'light'>('dark');

  useEffect(() => {
    const current = document.documentElement.getAttribute('data-bs-theme');
    setTheme(current === 'light' ? 'light' : 'dark');
  }, []);

  const toggleTheme = () => {
    const next = theme === 'dark' ? 'light' : 'dark';
    setTheme(next);
    document.documentElement.setAttribute('data-bs-theme', next);
    window.localStorage.setItem(STORAGE_KEYS.theme, next);
  };

  const targetLocale: Locale = locale === 'tr' ? 'en' : 'tr';
  const switchedPath = pathname.startsWith(`/${locale}`)
    ? pathname.replace(`/${locale}`, `/${targetLocale}`)
    : `/${targetLocale}`;

  const isModerator = user?.roles.some((r) => r === 'Moderator' || r === 'Admin') ?? false;

  return (
    <header className="sticky-top mf-navbar">
      <nav className="navbar navbar-expand-lg container py-2" aria-label={locale === 'en' ? 'Main navigation' : 'Ana gezinme'}>
        <Link href={`/${locale}`} className="navbar-brand d-flex align-items-center gap-2 fw-bold">
          <span
            className="d-inline-flex align-items-center justify-content-center rounded-2"
            style={{ width: 32, height: 32, backgroundColor: 'var(--mf-accent)', color: '#0b0e14' }}
          >
            <i className="bi bi-boxes" aria-hidden="true" />
          </span>
          <span>{dict.brand}</span>
        </Link>

        <button
          className="navbar-toggler"
          type="button"
          data-bs-toggle="collapse"
          data-bs-target="#mfMainNav"
          aria-controls="mfMainNav"
          aria-expanded="false"
          aria-label={locale === 'en' ? 'Toggle menu' : 'Menüyü aç'}
        >
          <span className="navbar-toggler-icon" />
        </button>

        <div className="collapse navbar-collapse" id="mfMainNav">
          <ul className="navbar-nav me-auto mb-2 mb-lg-0 gap-lg-1">
            <li className="nav-item">
              <Link className="nav-link" href={`/${locale}/games`}>{dict.nav.games}</Link>
            </li>
            <li className="nav-item">
              <Link className="nav-link" href={`/${locale}/search`}>{dict.nav.search}</Link>
            </li>
            <li className="nav-item">
              <Link className="nav-link" href={`/${locale}/collections`}>{dict.nav.collections}</Link>
            </li>
            <li className="nav-item">
              <Link className="nav-link" href={`/${locale}/modpacks`}>{dict.nav.modpacks}</Link>
            </li>
            <li className="nav-item">
              <Link className="nav-link" href={`/${locale}/forum`}>{dict.nav.forum}</Link>
            </li>
            <li className="nav-item">
              <Link className="nav-link" href={`/${locale}/studio`}>{dict.nav.studio}</Link>
            </li>
            <li className="nav-item">
              <Link className="nav-link" href={`/${locale}/plans`}>{dict.nav.plans}</Link>
            </li>
            {isModerator && (
              <li className="nav-item">
                <Link className="nav-link text-warning" href={`/${locale}/admin/moderation`}>{dict.nav.moderation}</Link>
              </li>
            )}
          </ul>

          <div className="d-flex flex-wrap align-items-center gap-2">
            <QuickSearchModal locale={locale} />

            <button
              type="button"
              className="btn btn-outline-secondary btn-sm position-relative"
              onClick={openCart}
              aria-label={dict.nav.cart}
            >
              <i className="bi bi-cart3" aria-hidden="true" />
              {cartItems.length > 0 && (
                <span className="position-absolute top-0 start-100 translate-middle badge rounded-pill bg-warning text-dark">
                  {cartItems.length}
                  <span className="visually-hidden">{dict.nav.cart}</span>
                </span>
              )}
            </button>

            <button
              type="button"
              className="btn btn-outline-secondary btn-sm"
              onClick={toggleTheme}
              aria-label={locale === 'en' ? 'Toggle theme' : 'Tema değiştir'}
            >
              <i className={`bi ${theme === 'dark' ? 'bi-sun' : 'bi-moon-stars'}`} aria-hidden="true" />
            </button>

            <Link href={switchedPath} className="btn btn-outline-secondary btn-sm text-uppercase">
              {targetLocale}
            </Link>

            {user ? (
              <div className="d-flex align-items-center gap-2">
                <div className="dropdown">
                  <button
                    type="button"
                    className="btn btn-outline-secondary btn-sm position-relative"
                    data-bs-toggle="dropdown"
                    aria-expanded="false"
                    aria-label={dict.nav.notifications}
                    onClick={() => void markAllNotificationsRead()}
                  >
                    <i className="bi bi-bell" aria-hidden="true" />
                    {unreadNotificationCount > 0 && (
                      <span className="position-absolute top-0 start-100 translate-middle badge rounded-pill bg-danger">
                        {unreadNotificationCount > 9 ? '9+' : unreadNotificationCount}
                        <span className="visually-hidden">unread</span>
                      </span>
                    )}
                  </button>
                  <div className="dropdown-menu dropdown-menu-end p-2" style={{ width: 300, maxWidth: '92vw' }}>
                    <div className="d-flex justify-content-between align-items-center px-2 pb-2 mb-1 border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
                      <strong className="small">{dict.nav.notifications}</strong>
                      <Link href={`/${locale}/notifications`} className="small text-decoration-none">
                        {dict.home.viewAll}
                      </Link>
                    </div>
                    {recentNotifications.length === 0 ? (
                      <div className="px-2 py-3 small mf-muted text-center">
                        {locale === 'en' ? 'No notifications yet.' : 'Henüz bildirim yok.'}
                      </div>
                    ) : (
                      <div className="d-flex flex-column gap-1" style={{ maxHeight: 260, overflowY: 'auto' }}>
                        {recentNotifications.slice(0, 6).map((item) => (
                          <Link
                            key={item.id}
                            href={item.linkUrl || `/${locale}/notifications`}
                            className="dropdown-item rounded small text-wrap py-2"
                          >
                            <div className="fw-semibold">{item.title}</div>
                            <div className="mf-muted" style={{ fontSize: '0.78rem' }}>{item.message}</div>
                          </Link>
                        ))}
                      </div>
                    )}
                  </div>
                </div>

                <Link href={`/${locale}/wishlist`} className="btn btn-outline-secondary btn-sm" aria-label={dict.nav.wishlist}>
                  <i className="bi bi-heart" aria-hidden="true" />
                </Link>

                <Link href={`/${locale}/messages`} className="btn btn-outline-secondary btn-sm" aria-label={dict.nav.messages}>
                  <i className="bi bi-chat-dots" aria-hidden="true" />
                </Link>

                <div className="dropdown">
                  <button
                    className="btn btn-sm mf-btn-accent dropdown-toggle"
                    type="button"
                    data-bs-toggle="dropdown"
                    aria-expanded="false"
                  >
                    {user.displayName}
                  </button>
                  <ul className="dropdown-menu dropdown-menu-end">
                    <li><Link className="dropdown-item" href={`/${locale}/library`}><i className="bi bi-collection-play me-2" aria-hidden="true" />{dict.nav.library}</Link></li>
                    <li><Link className="dropdown-item" href={`/${locale}/wishlist`}><i className="bi bi-heart me-2" aria-hidden="true" />{dict.nav.wishlist}</Link></li>
                    <li><Link className="dropdown-item" href={`/${locale}/orders`}><i className="bi bi-receipt me-2" aria-hidden="true" />{dict.nav.orders}</Link></li>
                    <li><Link className="dropdown-item" href={`/${locale}/profile/activity`}><i className="bi bi-activity me-2" aria-hidden="true" />{locale === 'en' ? 'My Activity & Logins' : 'Aktivite & Oturumlar'}</Link></li>
                    <li><Link className="dropdown-item" href={`/${locale}/studio`}><i className="bi bi-easel2 me-2" aria-hidden="true" />{dict.nav.studio}</Link></li>
                    <li><Link className="dropdown-item" href={`/${locale}/profile/settings`}><i className="bi bi-gear me-2" aria-hidden="true" />{dict.nav.settings}</Link></li>
                    <li><Link className="dropdown-item" href={`/${locale}/profile/api-keys`}><i className="bi bi-key me-2" aria-hidden="true" />{dict.nav.apiKeys}</Link></li>
                    <li><hr className="dropdown-divider" /></li>
                    <li>
                      <button type="button" className="dropdown-item text-danger" onClick={clearSession}>
                        {dict.nav.logout}
                      </button>
                    </li>
                  </ul>
                </div>
              </div>
            ) : (
              <>
                <Link href={`/${locale}/auth/login`} className="btn btn-outline-secondary btn-sm">
                  {dict.nav.login}
                </Link>
                <Link href={`/${locale}/auth/register`} className="btn mf-btn-accent btn-sm">
                  {dict.nav.register}
                </Link>
              </>
            )}
          </div>
        </div>
      </nav>
    </header>
  );
}

export function Footer({ locale, dict }: NavbarProps) {
  return (
    <footer className="border-top mt-5 py-4" style={{ borderColor: 'var(--mf-border)' }}>
      <div className="container d-flex flex-column flex-md-row justify-content-between align-items-center gap-3 small mf-muted">
        <div>
          <strong className="me-2 text-body">{dict.brand}</strong>
          <span>{dict.tagline}</span>
        </div>
        <div className="d-flex flex-wrap gap-3">
          <Link href={`/${locale}/games`} className="text-decoration-none mf-muted">{dict.nav.games}</Link>
          <Link href={`/${locale}/collections`} className="text-decoration-none mf-muted">{dict.nav.collections}</Link>
          <Link href={`/${locale}/modpacks`} className="text-decoration-none mf-muted">{dict.nav.modpacks}</Link>
          <Link href={`/${locale}/forum`} className="text-decoration-none mf-muted">{dict.nav.forum}</Link>
          <Link href={`/${locale}/plans`} className="text-decoration-none mf-muted">{dict.nav.plans}</Link>
          <Link href={`/${locale}/auth/admin-login`} className="text-decoration-none mf-muted">{dict.nav.adminLogin}</Link>
        </div>
      </div>
    </footer>
  );
}
