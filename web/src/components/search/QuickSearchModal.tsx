'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useCallback, useEffect, useRef, useState } from 'react';
import { RandomModButton } from '@/components/search/RandomModButton';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { RecentlyViewedModItem, SearchAutocompleteHit } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';
import { isSafeHttpUrl, loadRecentlyViewedMods } from '@/lib/playerHelpers';

interface QuickSearchModalProps {
  locale: Locale;
}

function isEditableTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  const tag = target.tagName;
  if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return true;
  return target.isContentEditable;
}

export function QuickSearchModal({ locale }: QuickSearchModalProps) {
  const router = useRouter();
  const isEn = locale === 'en';
  const inputRef = useRef<HTMLInputElement | null>(null);

  const [isOpen, setIsOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [hits, setHits] = useState<SearchAutocompleteHit[]>([]);
  const [recentMods, setRecentMods] = useState<RecentlyViewedModItem[]>([]);
  const [isLoading, setIsLoading] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [activeIndex, setActiveIndex] = useState(-1);

  const openModal = useCallback(() => {
    setRecentMods(loadRecentlyViewedMods().slice(0, 4));
    setErrorMessage(null);
    setActiveIndex(-1);
    setIsOpen(true);
  }, []);

  const closeModal = useCallback(() => {
    setIsOpen(false);
    setActiveIndex(-1);
  }, []);

  useEffect(() => {
    const onGlobalKeyDown = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
        event.preventDefault();
        if (isOpen) closeModal();
        else openModal();
        return;
      }

      if (event.key === '/' && !isOpen && !event.ctrlKey && !event.metaKey && !event.altKey) {
        if (isEditableTarget(event.target)) return;
        event.preventDefault();
        openModal();
        return;
      }

      if (event.key === 'Escape' && isOpen) {
        event.preventDefault();
        closeModal();
      }
    };

    window.addEventListener('keydown', onGlobalKeyDown);
    return () => window.removeEventListener('keydown', onGlobalKeyDown);
  }, [isOpen, openModal, closeModal]);

  useEffect(() => {
    if (!isOpen) return;
    const timer = window.setTimeout(() => {
      inputRef.current?.focus();
      inputRef.current?.select();
    }, 20);
    return () => window.clearTimeout(timer);
  }, [isOpen]);

  useEffect(() => {
    if (!isOpen) return;
    const trimmed = query.trim();
    if (trimmed.length < 2) {
      setHits([]);
      setIsLoading(false);
      setErrorMessage(null);
      setActiveIndex(-1);
      return;
    }

    const controller = new AbortController();
    const timer = window.setTimeout(async () => {
      setIsLoading(true);
      setErrorMessage(null);
      try {
        const qs = new URLSearchParams({ q: trimmed, limit: '8' });
        const result = await apiFetch<SearchAutocompleteHit[]>(
          `${API_ROUTES.searchAutocomplete}?${qs.toString()}`,
          { locale, skipAuth: true, signal: controller.signal }
        );
        setHits(Array.isArray(result) ? result : []);
        setActiveIndex(0);
      } catch (error) {
        if (error instanceof Error && error.name === 'AbortError') return;
        setHits([]);
        setErrorMessage(
          error instanceof Error
            ? error.message
            : isEn
              ? 'Search failed.'
              : 'Arama tamamlanamadı.'
        );
      } finally {
        setIsLoading(false);
      }
    }, 180);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [isOpen, query, locale, isEn]);

  const handleInputKeyDown = (event: React.KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'ArrowDown' && hits.length > 0) {
      event.preventDefault();
      setActiveIndex((prev) => (prev + 1) % hits.length);
    } else if (event.key === 'ArrowUp' && hits.length > 0) {
      event.preventDefault();
      setActiveIndex((prev) => (prev <= 0 ? hits.length - 1 : prev - 1));
    } else if (event.key === 'Enter') {
      if (activeIndex >= 0 && hits[activeIndex]) {
        event.preventDefault();
        const selected = hits[activeIndex];
        closeModal();
        router.push(`/${locale}/games/${selected.gameSlug}/mods/${selected.slug}`);
      } else if (query.trim().length > 0) {
        event.preventDefault();
        const q = query.trim();
        closeModal();
        router.push(`/${locale}/search?q=${encodeURIComponent(q)}`);
      }
    }
  };

  return (
    <>
      <button
        type="button"
        className="btn btn-outline-secondary btn-sm d-inline-flex align-items-center gap-2"
        onClick={openModal}
        aria-label={isEn ? 'Quick search (Ctrl+K)' : 'Hızlı arama (Ctrl+K)'}
      >
        <i className="bi bi-search" aria-hidden="true" />
        <span className="d-none d-xl-inline small mf-muted">{isEn ? 'Search' : 'Ara'}</span>
        <kbd className="mf-kbd d-none d-xl-inline">Ctrl+K</kbd>
      </button>

      {isOpen && (
        <>
          <div className="mf-overlay-backdrop" onClick={closeModal} aria-hidden="true" />
          <div
            className="mf-quick-search-panel p-3 d-flex flex-column gap-3"
            role="dialog"
            aria-modal="true"
            aria-label={isEn ? 'Quick Search Palette' : 'Hızlı Arama Paleti'}
          >
            <div className="d-flex align-items-center gap-2">
              <div className="input-group flex-grow-1">
                <span className="input-group-text">
                  <i className="bi bi-search" aria-hidden="true" />
                </span>
                <label htmlFor="quickSearchInput" className="visually-hidden">
                  {isEn ? 'Search mods or games' : 'Mod veya oyun ara'}
                </label>
                <input
                  ref={inputRef}
                  id="quickSearchInput"
                  type="search"
                  autoComplete="off"
                  className="form-control form-control-lg"
                  placeholder={isEn ? 'Jump to any mod or game...' : 'Herhangi bir mod veya oyuna git...'}
                  value={query}
                  onChange={(e) => setQuery(e.target.value)}
                  onKeyDown={handleInputKeyDown}
                />
              </div>
              <button
                type="button"
                className="btn-close"
                aria-label={isEn ? 'Close quick search' : 'Hızlı aramayı kapat'}
                onClick={closeModal}
              />
            </div>

            <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
              <RandomModButton
                locale={locale}
                className="btn btn-outline-info btn-sm"
                label={isEn ? 'Discover Random Mod' : 'Rastgele Mod Keşfet'}
                onBeforeNavigate={closeModal}
              />
              <div className="small mf-muted d-none d-sm-flex align-items-center gap-2">
                <span><kbd className="mf-kbd">↑↓</kbd> {isEn ? 'navigate' : 'gezin'}</span>
                <span><kbd className="mf-kbd">Enter</kbd> {isEn ? 'open' : 'aç'}</span>
                <span><kbd className="mf-kbd">Esc</kbd> {isEn ? 'close' : 'kapat'}</span>
              </div>
            </div>

            {errorMessage && (
              <div className="alert alert-danger py-2 px-3 small mb-0" role="alert">
                {errorMessage}
              </div>
            )}

            {query.trim().length >= 2 ? (
              <div className="d-flex flex-column gap-1" role="listbox" aria-label={isEn ? 'Search results' : 'Arama sonuçları'}>
                {isLoading ? (
                  <div className="p-3 small mf-muted d-flex align-items-center gap-2 justify-content-center">
                    <span className="spinner-border spinner-border-sm" aria-hidden="true" />
                    <span>{isEn ? 'Searching...' : 'Aranıyor...'}</span>
                  </div>
                ) : hits.length === 0 && !errorMessage ? (
                  <div className="p-3 text-center small mf-muted">
                    {isEn ? 'No quick matches found.' : 'Hızlı eşleşme bulunamadı.'}{' '}
                    <Link
                      href={`/${locale}/search?q=${encodeURIComponent(query.trim())}`}
                      onClick={closeModal}
                      className="text-decoration-none"
                    >
                      {isEn ? 'Full search →' : 'Detaylı arama →'}
                    </Link>
                  </div>
                ) : (
                  hits.map((hit, index) => (
                    <Link
                      key={hit.id}
                      role="option"
                      aria-selected={index === activeIndex}
                      href={`/${locale}/games/${hit.gameSlug}/mods/${hit.slug}`}
                      onClick={closeModal}
                      className={`d-flex align-items-center gap-3 p-2 rounded text-decoration-none text-body mf-autocomplete-item ${
                        index === activeIndex ? 'mf-autocomplete-item-active' : ''
                      }`}
                    >
                      {hit.thumbnailUrl && isSafeHttpUrl(hit.thumbnailUrl) ? (
                        <img
                          src={hit.thumbnailUrl}
                          alt={hit.title}
                          className="rounded object-fit-cover flex-shrink-0"
                          style={{ width: 56, height: 36 }}
                        />
                      ) : (
                        <span
                          className="rounded d-inline-flex align-items-center justify-content-center flex-shrink-0"
                          style={{ width: 56, height: 36, backgroundColor: 'var(--mf-bg-elevated)' }}
                        >
                          <i className="bi bi-box mf-muted" aria-hidden="true" />
                        </span>
                      )}
                      <div className="flex-grow-1 min-w-0">
                        <div className="fw-semibold small text-truncate">{hit.title}</div>
                        <div className="small mf-muted text-truncate">{hit.gameName}</div>
                      </div>
                      <span className={`badge flex-shrink-0 ${hit.isPaid && hit.priceCents > 0 ? 'mf-badge-paid' : 'mf-badge-clean'}`}>
                        {hit.isPaid && hit.priceCents > 0
                          ? formatPrice(hit.priceCents, locale)
                          : isEn
                            ? 'Free'
                            : 'Ücretsiz'}
                      </span>
                    </Link>
                  ))
                )}
              </div>
            ) : recentMods.length > 0 ? (
              <div className="d-flex flex-column gap-2">
                <div className="small fw-semibold mf-muted px-1">
                  <i className="bi bi-clock-history me-1" aria-hidden="true" />
                  {isEn ? 'Recently Viewed' : 'Son İncelediklerin'}
                </div>
                <div className="d-flex flex-column gap-1">
                  {recentMods.map((item) => (
                    <Link
                      key={item.id}
                      href={`/${locale}/games/${item.gameSlug}/mods/${item.slug}`}
                      onClick={closeModal}
                      className="d-flex align-items-center justify-content-between gap-2 p-2 rounded text-decoration-none text-body mf-autocomplete-item"
                    >
                      <div className="min-w-0">
                        <div className="small fw-semibold text-truncate">{item.title}</div>
                        <div className="small mf-muted text-truncate">{item.gameName}</div>
                      </div>
                      <i className="bi bi-arrow-right-short mf-muted fs-5" aria-hidden="true" />
                    </Link>
                  ))}
                </div>
              </div>
            ) : (
              <div className="p-2 text-center small mf-muted">
                {isEn
                  ? 'Type at least 2 characters to search or hit "Discover Random Mod".'
                  : 'Aramak için en az 2 karakter yazın veya "Rastgele Mod Keşfet" butonunu deneyin.'}
              </div>
            )}
          </div>
        </>
      )}
    </>
  );
}
