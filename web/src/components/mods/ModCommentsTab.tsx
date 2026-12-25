'use client';

import { useMemo, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { ModComment, RatingBreakdownDto } from '@/lib/api/contracts';
import type { Dictionary, Locale } from '@/lib/i18n/dictionaries';
import { calculateStarPercent } from '@/lib/playerHelpers';

interface ModCommentsTabProps {
  modId: string;
  comments: ModComment[];
  ratingBreakdown: RatingBreakdownDto | null;
  canModerateMod: boolean;
  locale: Locale;
  dict: Dictionary;
  onCommentsChange: (next: ModComment[]) => void;
  onRefreshBreakdown: () => Promise<void>;
}

function deriveBreakdownFromComments(comments: ModComment[]): RatingBreakdownDto {
  const counts = [0, 0, 0, 0, 0];
  let sum = 0;
  let total = 0;
  for (const comment of comments) {
    if (comment.parentCommentId) continue;
    const r = typeof comment.rating === 'number' ? Math.round(comment.rating) : 0;
    if (r >= 1 && r <= 5) {
      counts[r - 1] += 1;
      sum += r;
      total += 1;
    }
  }
  return {
    averageRating: total > 0 ? Math.round((sum / total) * 10) / 10 : 0,
    reviewCount: total,
    star1: counts[0],
    star2: counts[1],
    star3: counts[2],
    star4: counts[3],
    star5: counts[4],
  };
}

function sortPinnedFirst(list: ModComment[]): ModComment[] {
  return [...list].sort((a, b) => {
    if (a.isPinned !== b.isPinned) return a.isPinned ? -1 : 1;
    return new Date(a.createdAtUtc).getTime() - new Date(b.createdAtUtc).getTime();
  });
}

export function ModCommentsTab({
  modId,
  comments,
  ratingBreakdown,
  canModerateMod,
  locale,
  dict,
  onCommentsChange,
  onRefreshBreakdown,
}: ModCommentsTabProps) {
  const { user, showToast } = useAppAuth();
  const isEn = locale === 'en';

  const [newComment, setNewComment] = useState('');
  const [commentRating, setCommentRating] = useState(0);
  const [replyingToId, setReplyingToId] = useState<string | null>(null);
  const [replyBody, setReplyBody] = useState('');
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [pinningId, setPinningId] = useState<string | null>(null);

  const breakdown = useMemo(
    () => ratingBreakdown ?? deriveBreakdownFromComments(comments),
    [ratingBreakdown, comments]
  );

  const { topLevel, repliesByParent } = useMemo(() => {
    const idSet = new Set(comments.map((c) => c.id));
    const parents: ModComment[] = [];
    const grouped = new Map<string, ModComment[]>();

    for (const comment of comments) {
      if (comment.parentCommentId && idSet.has(comment.parentCommentId)) {
        const list = grouped.get(comment.parentCommentId) ?? [];
        list.push(comment);
        grouped.set(comment.parentCommentId, list);
      } else {
        parents.push(comment);
      }
    }

    return {
      topLevel: sortPinnedFirst(parents),
      repliesByParent: grouped,
    };
  }, [comments]);

  const handleAddComment = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!newComment.trim()) return;
    setIsSubmitting(true);
    try {
      const created = await apiFetch<ModComment>(`${API_ROUTES.mods}/${modId}/comments`, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          parentCommentId: null,
          body: newComment.trim(),
          rating: commentRating > 0 ? commentRating : null,
        }),
      });
      onCommentsChange(sortPinnedFirst([...comments, created]));
      const hadRating = commentRating > 0;
      setNewComment('');
      setCommentRating(0);
      showToast(isEn ? 'Comment posted.' : 'Yorum eklendi.', 'success');
      if (hadRating) {
        await onRefreshBreakdown();
      }
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleAddReply = async (event: React.FormEvent, parentId: string) => {
    event.preventDefault();
    if (!replyBody.trim()) return;
    setIsSubmitting(true);
    try {
      const created = await apiFetch<ModComment>(`${API_ROUTES.mods}/${modId}/comments`, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          parentCommentId: parentId,
          body: replyBody.trim(),
          rating: null,
        }),
      });
      onCommentsChange(sortPinnedFirst([...comments, created]));
      setReplyBody('');
      setReplyingToId(null);
      showToast(isEn ? 'Reply posted.' : 'Yanıt gönderildi.', 'success');
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleTogglePin = async (commentId: string) => {
    setPinningId(commentId);
    try {
      const updated = await apiFetch<ModComment>(`${API_ROUTES.comments}/${commentId}/pin`, {
        method: 'POST',
        locale,
      });
      const nextList = comments.map((c) => (c.id === commentId ? { ...c, isPinned: updated.isPinned } : c));
      onCommentsChange(sortPinnedFirst(nextList));
      showToast(
        updated.isPinned
          ? isEn
            ? 'Comment pinned.'
            : 'Yorum sabitlendi.'
          : isEn
            ? 'Comment unpinned.'
            : 'Yorum sabitlemesi kaldırıldı.',
        'info'
      );
    } catch (error) {
      showToast(error instanceof Error ? error.message : dict.common.errorTitle, 'danger');
    } finally {
      setPinningId(null);
    }
  };

  const starRows: { star: number; count: number }[] = [
    { star: 5, count: breakdown.star5 },
    { star: 4, count: breakdown.star4 },
    { star: 3, count: breakdown.star3 },
    { star: 2, count: breakdown.star2 },
    { star: 1, count: breakdown.star1 },
  ];

  const renderCommentCard = (c: ModComment, isReply: boolean) => {
    const replies = !isReply ? repliesByParent.get(c.id) ?? [] : [];
    const isReplyingHere = replyingToId === c.id;

    return (
      <div key={c.id} className="d-flex flex-column gap-2">
        <div className="mf-elevated p-3">
          <div className="d-flex flex-wrap justify-content-between align-items-start gap-2 mb-1">
            <div className="d-flex flex-wrap align-items-center gap-2 small">
              <strong>{c.authorNameSnapshot}</strong>
              {c.isAuthorBadge && (
                <span className="badge mf-badge-accent">{isEn ? 'Author' : 'Yazar'}</span>
              )}
              {c.isVerifiedDownload && (
                <span className="badge mf-badge-clean">
                  <i className="bi bi-check2-circle me-1" aria-hidden="true" />
                  {isEn ? 'Verified ✓' : 'İndirdi ✓'}
                </span>
              )}
              {c.isPinned && (
                <span className="badge text-bg-info">
                  <i className="bi bi-pin-angle-fill me-1" aria-hidden="true" />
                  {isEn ? 'Pinned' : 'Sabit'}
                </span>
              )}
              {typeof c.rating === 'number' && c.rating >= 1 && (
                <span className="text-warning" aria-label={`${c.rating}/5`}>
                  {'★'.repeat(Math.min(5, Math.round(c.rating)))}
                  {'☆'.repeat(Math.max(0, 5 - Math.round(c.rating)))}
                </span>
              )}
            </div>

            <div className="d-flex align-items-center gap-2">
              {user && !isReply && (
                <button
                  type="button"
                  className="btn btn-link btn-sm p-0 text-decoration-none small"
                  onClick={() => {
                    setReplyingToId(isReplyingHere ? null : c.id);
                    setReplyBody('');
                  }}
                >
                  <i className="bi bi-reply me-1" aria-hidden="true" />
                  {isEn ? 'Reply' : 'Yanıtla'}
                </button>
              )}
              {canModerateMod && !isReply && (
                <button
                  type="button"
                  className={`btn btn-sm py-0 px-2 ${c.isPinned ? 'btn-info' : 'btn-outline-secondary'}`}
                  disabled={pinningId === c.id}
                  onClick={() => void handleTogglePin(c.id)}
                  aria-label={c.isPinned ? (isEn ? 'Unpin comment' : 'Sabitlemeyi kaldır') : isEn ? 'Pin comment' : 'Yorumu sabitle'}
                >
                  <i className="bi bi-pin-angle me-1" aria-hidden="true" />
                  {c.isPinned ? (isEn ? 'Unpin' : 'Kaldır') : isEn ? 'Pin' : 'Sabitle'}
                </button>
              )}
            </div>
          </div>

          <p className="mb-0 small mf-prewrap">{c.body}</p>

          {isReplyingHere && (
            <form
              onSubmit={(e) => void handleAddReply(e, c.id)}
              className="mt-3 pt-2 border-top d-flex flex-column gap-2"
              style={{ borderColor: 'var(--mf-border)' }}
            >
              <label htmlFor={`reply-${c.id}`} className="visually-hidden">
                {isEn ? 'Write a reply' : 'Yanıt yaz'}
              </label>
              <textarea
                id={`reply-${c.id}`}
                rows={2}
                className="form-control form-control-sm"
                placeholder={isEn ? 'Write your reply...' : 'Yanıtınızı yazın...'}
                value={replyBody}
                onChange={(e) => setReplyBody(e.target.value)}
                required
              />
              <div className="d-flex justify-content-end gap-2">
                <button
                  type="button"
                  className="btn btn-outline-secondary btn-sm"
                  onClick={() => setReplyingToId(null)}
                >
                  {dict.common.cancel}
                </button>
                <button type="submit" className="btn mf-btn-accent btn-sm" disabled={isSubmitting}>
                  {isEn ? 'Post Reply' : 'Yanıtla'}
                </button>
              </div>
            </form>
          )}
        </div>

        {replies.length > 0 && (
          <div className="mf-comment-reply d-flex flex-column gap-2">
            {replies.map((reply) => renderCommentCard(reply, true))}
          </div>
        )}
      </div>
    );
  };

  return (
    <div className="d-flex flex-column gap-3">
      <div className="mf-elevated p-3">
        <div className="row g-3 align-items-center">
          <div className="col-12 col-sm-4 text-center border-end-sm" style={{ borderColor: 'var(--mf-border)' }}>
            <div className="display-6 fw-bold text-warning lh-1 mb-1">
              {breakdown.reviewCount > 0 ? breakdown.averageRating.toFixed(1) : '-'}
            </div>
            <div className="small text-warning mb-1" aria-hidden="true">
              {'★'.repeat(Math.round(breakdown.averageRating))}
              {'☆'.repeat(Math.max(0, 5 - Math.round(breakdown.averageRating)))}
            </div>
            <div className="small mf-muted">
              {breakdown.reviewCount} {isEn ? 'reviews' : 'değerlendirme'}
            </div>
          </div>
          <div className="col-12 col-sm-8 d-flex flex-column gap-2">
            {starRows.map(({ star, count }) => {
              const pct = calculateStarPercent(count, breakdown.reviewCount);
              return (
                <div key={star} className="d-flex align-items-center gap-2 small">
                  <span className="flex-shrink-0" style={{ width: 32 }}>
                    {star}★
                  </span>
                  <div
                    className="mf-rating-bar flex-grow-1"
                    role="progressbar"
                    aria-label={`${star} ${isEn ? 'stars' : 'yıldız'}`}
                    aria-valuenow={pct}
                    aria-valuemin={0}
                    aria-valuemax={100}
                  >
                    <div className="mf-rating-bar-fill" style={{ width: `${pct}%` }} />
                  </div>
                  <span className="mf-muted text-end flex-shrink-0" style={{ width: 40 }}>
                    {pct}%
                  </span>
                </div>
              );
            })}
          </div>
        </div>
      </div>

      {user && (
        <form onSubmit={handleAddComment} className="mf-elevated p-3 d-flex flex-column gap-2 mb-1">
          <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
            <label htmlFor="commentBody" className="form-label small mf-muted mb-0">
              {isEn ? 'Write a comment or review' : 'Yorum veya değerlendirme ekle'}
            </label>
            <div className="d-flex align-items-center gap-1" role="group" aria-label={dict.mod.ratingLabel}>
              <span className="small mf-muted me-1">{dict.mod.ratingLabel}:</span>
              {[1, 2, 3, 4, 5].map((star) => (
                <button
                  key={star}
                  type="button"
                  className={`mf-star-btn fs-5 ${star <= commentRating ? 'mf-star-btn-active' : ''}`}
                  aria-label={`${star} ${isEn ? 'stars' : 'yıldız'}`}
                  aria-pressed={commentRating === star}
                  onClick={() => setCommentRating((prev) => (prev === star ? 0 : star))}
                >
                  <i className={`bi ${star <= commentRating ? 'bi-star-fill' : 'bi-star'}`} aria-hidden="true" />
                </button>
              ))}
              {commentRating > 0 && (
                <span className="small text-warning ms-1">{commentRating}/5</span>
              )}
            </div>
          </div>
          <textarea
            id="commentBody"
            className="form-control"
            rows={3}
            value={newComment}
            onChange={(e) => setNewComment(e.target.value)}
            required
          />
          <button type="submit" className="btn mf-btn-accent btn-sm align-self-end" disabled={isSubmitting}>
            {dict.common.submit}
          </button>
        </form>
      )}

      {topLevel.length === 0 ? (
        <p className="small mf-muted mb-0">{isEn ? 'No comments yet.' : 'Henüz yorum yok.'}</p>
      ) : (
        topLevel.map((comment) => renderCommentCard(comment, false))
      )}
    </div>
  );
}
