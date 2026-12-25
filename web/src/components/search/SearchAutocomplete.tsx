'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useRef, useState } from 'react';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { SearchAutocompleteHit } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface SearchAutocompleteProps {
  id: string;
  name?: string;
  locale: Locale;
  defaultValue?: string;
  placeholder?: string;
  inputClassName?: string;
  label?: string;
}

export function SearchAutocomplete({
  id,
  name = 'q',
  locale,
  defaultValue = '',
  placeholder,
  inputClassName = 'form-control',
  label,
}: SearchAutocompleteProps) {
  const router = useRouter();
  const wrapperRef = useRef<HTMLDivElement | null>(null);
  const [query, setQuery] = useState(defaultValue);
  const [hits, setHits] = useState<SearchAutocompleteHit[]>([]);
  const [isOpen, setIsOpen] = useState(false);
  const [isLoading, setIsLoading] = useState(false);
  const [activeIndex, setActiveIndex] = useState(-1);

  useEffect(() => {
    setQuery(defaultValue);
  }, [defaultValue]);

  useEffect(() => {
    const onOutsideClick = (event: MouseEvent) => {
      if (wrapperRef.current && !wrapperRef.current.contains(event.target as Node)) {
        setIsOpen(false);
      }
    };
    document.addEventListener('mousedown', onOutsideClick);
    return () => document.removeEventListener('mousedown', onOutsideClick);
  }, []);

  useEffect(() => {
    const trimmed = query.trim();
    if (trimmed.length < 2) {
      setHits([]);
      setIsOpen(false);
      setIsLoading(false);
      return;
    }

    const controller = new AbortController();
    const timer = window.setTimeout(async () => {
      setIsLoading(true);
      try {
        const qs = new URLSearchParams({ q: trimmed, limit: '8' });
        const result = await apiFetch<SearchAutocompleteHit[]>(`${API_ROUTES.searchAutocomplete}?${qs.toString()}`, {
          locale,
          skipAuth: true,
          signal: controller.signal,
        });
        setHits(Array.isArray(result) ? result : []);
        setActiveIndex(-1);
        setIsOpen(true);
      } catch (err) {
        if (err instanceof Error && err.name === 'AbortError') return;
        setHits([]);
      } finally {
        setIsLoading(false);
      }
    }, 220);

    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [query, locale]);

  const handleKeyDown = (event: React.KeyboardEvent<HTMLInputElement>) => {
    if (!isOpen || hits.length === 0) return;

    if (event.key === 'ArrowDown') {
      event.preventDefault();
      setActiveIndex((prev) => (prev + 1) % hits.length);
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      setActiveIndex((prev) => (prev <= 0 ? hits.length - 1 : prev - 1));
    } else if (event.key === 'Escape') {
      setIsOpen(false);
    } else if (event.key === 'Enter' && activeIndex >= 0 && hits[activeIndex]) {
      event.preventDefault();
      const hit = hits[activeIndex];
      setIsOpen(false);
      router.push(`/${locale}/games/${hit.gameSlug}/mods/${hit.slug}`);
    }
  };

  const listId = `${id}-listbox`;

  return (
    <div ref={wrapperRef} className="position-relative flex-grow-1">
      {label ? (
        <label htmlFor={id} className="form-label small mf-muted mb-1">
          {label}
        </label>
      ) : (
        <label htmlFor={id} className="visually-hidden">
          {placeholder ?? 'Search'}
        </label>
      )}
      <input
        id={id}
        name={name}
        type="search"
        autoComplete="off"
        role="combobox"
        aria-expanded={isOpen}
        aria-controls={listId}
        aria-autocomplete="list"
        className={inputClassName}
        placeholder={placeholder}
        value={query}
        onChange={(e) => setQuery(e.target.value)}
        onFocus={() => {
          if (hits.length > 0) setIsOpen(true);
        }}
        onKeyDown={handleKeyDown}
      />

      {isOpen && (
        <div id={listId} role="listbox" className="mf-autocomplete-menu p-1">
          {isLoading ? (
            <div className="p-2 small mf-muted d-flex align-items-center gap-2">
              <span className="spinner-border spinner-border-sm" aria-hidden="true" />
              <span>{locale === 'en' ? 'Searching...' : 'Aranıyor...'}</span>
            </div>
          ) : hits.length === 0 ? (
            <div className="p-2 small mf-muted">
              {locale === 'en' ? 'No quick matches found.' : 'Hızlı sonuç bulunamadı.'}
            </div>
          ) : (
            hits.map((hit, idx) => (
              <Link
                key={hit.id}
                role="option"
                aria-selected={idx === activeIndex}
                href={`/${locale}/games/${hit.gameSlug}/mods/${hit.slug}`}
                onClick={() => setIsOpen(false)}
                className={`d-flex align-items-center gap-2 p-2 rounded text-decoration-none text-body mf-autocomplete-item ${idx === activeIndex ? 'mf-autocomplete-item-active' : ''}`}
              >
                {hit.thumbnailUrl ? (
                  <img
                    src={hit.thumbnailUrl}
                    alt={hit.title}
                    className="rounded object-fit-cover flex-shrink-0"
                    style={{ width: 48, height: 32 }}
                  />
                ) : (
                  <span
                    className="rounded d-inline-flex align-items-center justify-content-center flex-shrink-0"
                    style={{ width: 48, height: 32, backgroundColor: 'var(--mf-bg-elevated)' }}
                  >
                    <i className="bi bi-box mf-muted" aria-hidden="true" />
                  </span>
                )}
                <div className="flex-grow-1 min-w-0">
                  <div className="small fw-semibold text-truncate">{hit.title}</div>
                  <div className="small mf-muted text-truncate">{hit.gameName}</div>
                </div>
                <span className={`badge flex-shrink-0 ${hit.isPaid && hit.priceCents > 0 ? 'mf-badge-paid' : 'mf-badge-clean'}`}>
                  {hit.isPaid && hit.priceCents > 0
                    ? formatPrice(hit.priceCents, locale)
                    : locale === 'en'
                      ? 'Free'
                      : 'Ücretsiz'}
                </span>
              </Link>
            ))
          )}
        </div>
      )}
    </div>
  );
}
