'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { ForumCategory, ForumTopic, PagedResponse } from '@/lib/api/contracts';

export default function ForumPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const { user, showToast } = useAppAuth();

  const [categories, setCategories] = useState<ForumCategory[]>([]);
  const [topics, setTopics] = useState<ForumTopic[]>([]);
  const [selectedCat, setSelectedCat] = useState<string>('');
  const [newTitle, setNewTitle] = useState('');
  const [newBody, setNewBody] = useState('');
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadForum = useCallback(async (categoryId: string) => {
    setIsLoading(true);
    setError(null);
    try {
      const catParam = categoryId ? `?categoryId=${categoryId}` : '';
      const [catData, topicData] = await Promise.all([
        apiFetch<ForumCategory[]>(`${API_ROUTES.forum}/categories`, { skipAuth: true }),
        apiFetch<PagedResponse<ForumTopic>>(`${API_ROUTES.forum}/topics${catParam}`, { skipAuth: true }),
      ]);
      setCategories(catData);
      setTopics(topicData.items);
      if (!categoryId && catData.length > 0) {
        setSelectedCat(catData[0].id);
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Forum yüklenemedi.');
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadForum('');
  }, [loadForum]);

  const handleCreateTopic = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedCat || !newTitle.trim() || !newBody.trim()) return;
    try {
      const created = await apiFetch<ForumTopic>(`${API_ROUTES.forum}/topics`, {
        method: 'POST',
        body: JSON.stringify({ categoryId: selectedCat, title: newTitle.trim(), body: newBody.trim() }),
      });
      setTopics((prev) => [created, ...prev]);
      setNewTitle('');
      setNewBody('');
      showToast('Konu açıldı.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : 'Konu açılamadı.', 'danger');
    }
  };

  return (
    <div className="d-flex flex-column gap-4">
      <div>
        <h1 className="h3 mb-1">Topluluk Forumu</h1>
        <p className="mf-muted mb-0">Mod geliştirme, yükleme sırası ve genel oyun tartışmaları.</p>
      </div>

      {error && <ErrorAlert title="Hata" message={error} onRetry={() => void loadForum('')} />}

      <div className="row g-3">
        {categories.map((cat) => (
          <div key={cat.id} className="col-12 col-md-4">
            <button
              type="button"
              className={`mf-surface p-3 w-100 text-start ${selectedCat === cat.id ? 'border-warning' : ''}`}
              onClick={() => { setSelectedCat(cat.id); void loadForum(cat.id); }}
            >
              <div className="fw-semibold">{locale === 'en' ? cat.nameEn : cat.nameTr}</div>
              <div className="small mf-muted">{cat.description}</div>
              <div className="small mt-1 text-warning">{cat.topicCount} konu</div>
            </button>
          </div>
        ))}
      </div>

      {user && (
        <form onSubmit={handleCreateTopic} className="mf-surface p-3 d-flex flex-column gap-2">
          <h2 className="h6 mb-0">Yeni Konu Aç</h2>
          <input className="form-control form-control-sm" placeholder="Konu başlığı" value={newTitle} onChange={(e) => setNewTitle(e.target.value)} required />
          <textarea className="form-control form-control-sm" rows={2} placeholder="İçerik..." value={newBody} onChange={(e) => setNewBody(e.target.value)} required />
          <button type="submit" className="btn mf-btn-accent btn-sm align-self-end">Yayınla</button>
        </form>
      )}

      {isLoading ? (
        <LoadingSkeleton rows={4} variant="list" />
      ) : topics.length === 0 ? (
        <EmptyState title="Konu yok" hint="Bu kategoride henüz konu açılmamış." icon="bi-chat-square-text" />
      ) : (
        <div className="d-flex flex-column gap-2">
          {topics.map((topic) => (
            <Link key={topic.id} href={`/${locale}/forum/topics/${topic.id}`} className="text-decoration-none">
              <article className="mf-surface mf-card-hover p-3 d-flex flex-wrap justify-content-between align-items-center gap-2">
                <div>
                  <div className="d-flex align-items-center gap-2">
                    {topic.isPinned && <span className="badge mf-badge-accent">Sabit</span>}
                    <strong className="text-body">{topic.title}</strong>
                  </div>
                  <div className="small mf-muted">Yazan: {topic.authorNameSnapshot}</div>
                </div>
                <div className="small mf-muted">{topic.replyCount} yanıt • {topic.viewCount} görüntülenme</div>
              </article>
            </Link>
          ))}
        </div>
      )}
    </div>
  );
}
