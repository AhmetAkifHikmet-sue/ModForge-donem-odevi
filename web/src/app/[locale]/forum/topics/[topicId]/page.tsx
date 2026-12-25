'use client';

import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { ForumTopic } from '@/lib/api/contracts';

export default function ForumTopicPage() {
  const params = useParams<{ topicId: string }>();
  const { user, showToast } = useAppAuth();
  const [topic, setTopic] = useState<ForumTopic | null>(null);
  const [reply, setReply] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(true);

  const loadTopic = useCallback(async () => {
    setIsLoading(true);
    setError(null);
    try {
      const data = await apiFetch<ForumTopic>(`${API_ROUTES.forum}/topics/${params.topicId}`, { skipAuth: true });
      setTopic(data);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Konu yüklenemedi.');
    } finally {
      setIsLoading(false);
    }
  }, [params.topicId]);

  useEffect(() => {
    void loadTopic();
  }, [loadTopic]);

  const handleReply = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reply.trim()) return;
    try {
      await apiFetch(`${API_ROUTES.forum}/topics/${params.topicId}/posts`, {
        method: 'POST',
        body: JSON.stringify({ body: reply.trim() }),
      });
      setReply('');
      await loadTopic();
      showToast('Yanıt gönderildi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : 'Yanıt gönderilemedi.', 'danger');
    }
  };

  if (isLoading) return <LoadingSkeleton rows={3} variant="list" />;
  if (error || !topic) return <ErrorAlert title="Hata" message={error ?? 'Konu bulunamadı.'} onRetry={loadTopic} />;

  return (
    <div className="d-flex flex-column gap-4">
      <article className="mf-hero p-4">
        <h1 className="h3 mb-2">{topic.title}</h1>
        <div className="small mf-muted mb-3">Yazan: {topic.authorNameSnapshot}</div>
        <p className="mb-0 mf-prewrap">{topic.body}</p>
      </article>

      <div className="d-flex flex-column gap-2">
        {(topic.posts ?? []).map((post) => (
          <div key={post.id} className="mf-surface p-3">
            <div className="small fw-semibold mb-1">{post.authorNameSnapshot}</div>
            <p className="mb-0 small mf-prewrap">{post.body}</p>
          </div>
        ))}
      </div>

      {user && !topic.isLocked && (
        <form onSubmit={handleReply} className="mf-surface p-3 d-flex flex-column gap-2">
          <label htmlFor="forumReply" className="form-label small mb-0">Yanıt yaz</label>
          <textarea id="forumReply" className="form-control" rows={3} value={reply} onChange={(e) => setReply(e.target.value)} required />
          <button type="submit" className="btn mf-btn-accent btn-sm align-self-end">Gönder</button>
        </form>
      )}
    </div>
  );
}
