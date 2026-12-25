'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { FollowDetailsResponse } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface UserProfileActionsProps {
  targetUserId: string;
  locale: Locale;
}

export function UserProfileActions({ targetUserId, locale }: UserProfileActionsProps) {
  const { user, showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [isFollowing, setIsFollowing] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [copiedId, setCopiedId] = useState(false);

  const isSelf = user?.id === targetUserId;

  useEffect(() => {
    if (!user || isSelf) {
      setIsFollowing(false);
      return;
    }
    const controller = new AbortController();
    void apiFetch<FollowDetailsResponse>(`${API_ROUTES.follows}/details`, {
      locale,
      signal: controller.signal,
    })
      .then((res) => {
        const following = (res.authors ?? []).some((a) => a.userId === targetUserId);
        setIsFollowing(following);
      })
      .catch(() => {
        // Keep default false if follow details are unavailable.
      });
    return () => controller.abort();
  }, [user, isSelf, targetUserId, locale]);

  const handleToggleFollow = async () => {
    if (!user) {
      showToast(
        isEn ? 'Sign in to follow authors.' : 'Yazarları takip etmek için giriş yapın.',
        'warning'
      );
      return;
    }
    setIsBusy(true);
    try {
      const res = await apiFetch<{ isFollowing: boolean }>(`${API_ROUTES.follows}/toggle`, {
        method: 'POST',
        locale,
        body: JSON.stringify({ targetType: 2, targetId: targetUserId }),
      });
      setIsFollowing(Boolean(res.isFollowing));
      showToast(
        res.isFollowing
          ? isEn
            ? 'Author followed!'
            : 'Yazar takip edildi!'
          : isEn
            ? 'Unfollowed author.'
            : 'Takip bırakıldı.',
        'info'
      );
    } catch (error) {
      showToast(
        error instanceof Error
          ? error.message
          : isEn
            ? 'Follow action failed.'
            : 'Takip işlemi başarısız oldu.',
        'danger'
      );
    } finally {
      setIsBusy(false);
    }
  };

  const handleCopyUserId = async () => {
    try {
      await navigator.clipboard.writeText(targetUserId);
      setCopiedId(true);
      showToast(isEn ? 'User ID copied for Direct Messages.' : 'Kullanıcı ID DM için kopyalandı.', 'info');
      window.setTimeout(() => setCopiedId(false), 1800);
    } catch {
      showToast(isEn ? 'Could not copy ID.' : 'ID kopyalanamadı.', 'warning');
    }
  };

  return (
    <div className="d-flex flex-wrap gap-2">
      {!isSelf && (
        <button
          type="button"
          className={`btn btn-sm ${isFollowing ? 'btn-outline-warning' : 'mf-btn-accent'}`}
          disabled={isBusy}
          onClick={() => void handleToggleFollow()}
        >
          <i className={`bi ${isFollowing ? 'bi-heart-fill' : 'bi-heart'} me-1`} aria-hidden="true" />
          {isFollowing ? (isEn ? 'Following' : 'Takip Ediliyor') : isEn ? 'Follow Author' : 'Yazarı Takip Et'}
        </button>
      )}
      <Link
        href={`/${locale}/messages?to=${encodeURIComponent(targetUserId)}`}
        className="btn btn-outline-info btn-sm"
      >
        <i className="bi bi-chat-dots me-1" aria-hidden="true" />
        {isEn ? 'Send DM' : 'DM Gönder'}
      </Link>
      <button
        type="button"
        className="btn btn-outline-secondary btn-sm"
        onClick={() => void handleCopyUserId()}
      >
        <i className={`bi ${copiedId ? 'bi-check2' : 'bi-clipboard'} me-1`} aria-hidden="true" />
        {copiedId ? (isEn ? 'Copied ID' : 'ID Kopyalandı') : isEn ? 'Copy ID' : 'ID Kopyala'}
      </button>
    </div>
  );
}
