'use client';

import { useParams, useSearchParams } from 'next/navigation';
import { Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useAppAuth, useRealtime } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatBytes, getStoredAccessToken } from '@/lib/api/apiClient';
import {
  ALLOWED_MESSAGE_ATTACHMENT_EXTS,
  API_BASE_URL,
  API_ROUTES,
  MAX_MESSAGE_ATTACHMENT_BYTES,
} from '@/lib/api/constants';
import type {
  DirectConversation,
  DirectMessage,
  MessageAttachmentDto,
} from '@/lib/api/contracts';

function getPeerId(conv: DirectConversation, currentUserId: string): string {
  return conv.userAId === currentUserId ? conv.userBId : conv.userAId;
}

function getPeerLabel(conv: DirectConversation, currentUserId: string): string {
  const peerId = getPeerId(conv, currentUserId);
  const peerMsg = conv.messages?.find((m) => m.senderUserId === peerId);
  return peerMsg?.senderNameSnapshot || peerId.slice(0, 8);
}

function isImageAttachment(fileName?: string | null, contentType?: string | null): boolean {
  if (contentType?.startsWith('image/')) return true;
  if (!fileName) return false;
  const lower = fileName.toLowerCase();
  return ['.png', '.jpg', '.jpeg', '.webp'].some((ext) => lower.endsWith(ext));
}

function AuthenticatedAttachment({ attachment }: { attachment: MessageAttachmentDto }) {
  const [blobUrl, setBlobUrl] = useState<string | null>(null);
  const isImage = isImageAttachment(attachment.fileName, attachment.contentType);

  useEffect(() => {
    let active = true;
    let createdUrl: string | null = null;
    const token = getStoredAccessToken();
    const url = attachment.downloadUrl.startsWith('http')
      ? attachment.downloadUrl
      : `${API_BASE_URL}${attachment.downloadUrl}`;

    void fetch(url, {
      headers: token ? { Authorization: `Bearer ${token}` } : undefined,
      cache: 'no-store',
    })
      .then((res) => (res.ok ? res.blob() : null))
      .then((blob) => {
        if (!active || !blob) return;
        createdUrl = URL.createObjectURL(blob);
        setBlobUrl(createdUrl);
      })
      .catch(() => undefined);

    return () => {
      active = false;
      if (createdUrl) URL.revokeObjectURL(createdUrl);
    };
  }, [attachment.downloadUrl]);

  if (isImage) {
    if (!blobUrl) {
      return <span className="small mf-muted">{attachment.fileName}</span>;
    }
    return (
      <a href={blobUrl} target="_blank" rel="noopener noreferrer">
        <img
          src={blobUrl}
          alt={attachment.fileName}
          className="rounded img-fluid"
          style={{ maxHeight: 180 }}
        />
      </a>
    );
  }

  return (
    <a
      href={blobUrl ?? '#'}
      download={attachment.fileName}
      aria-disabled={!blobUrl}
      className={`btn btn-outline-secondary btn-sm py-0 ${blobUrl ? '' : 'disabled'}`}
    >
      <i className="bi bi-paperclip me-1" aria-hidden="true" />
      {attachment.fileName} ({formatBytes(attachment.sizeBytes)})
    </a>
  );
}

function MessagesPageContent() {
  const params = useParams<{ locale: string }>();
  const searchParams = useSearchParams();
  const toParam = searchParams.get('to')?.trim() ?? '';
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, showToast } = useAppAuth();
  const { hubConnection, onlineUserIds } = useRealtime();

  const [conversations, setConversations] = useState<DirectConversation[]>([]);
  const [hasLoadedConversations, setHasLoadedConversations] = useState(false);
  const [selectedConvId, setSelectedConvId] = useState<string | null>(null);
  const [threadMessages, setThreadMessages] = useState<DirectMessage[]>([]);
  const [threadSearch, setThreadSearch] = useState('');
  const [newPeerId, setNewPeerId] = useState(toParam);
  const [draftBody, setDraftBody] = useState('');
  const [pendingAttachment, setPendingAttachment] = useState<MessageAttachmentDto | null>(null);
  const [pendingPreviewUrl, setPendingPreviewUrl] = useState<string | null>(null);
  const [isUploading, setIsUploading] = useState(false);
  const [isSending, setIsSending] = useState(false);
  const [typingConvIds, setTypingConvIds] = useState<Record<string, boolean>>({});
  const [unreadCounts, setUnreadCounts] = useState<Record<string, number>>({});
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const lastTypingSentRef = useRef<number>(0);
  const typingTimeoutsRef = useRef<Record<string, number>>({});
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const conversationsRef = useRef<DirectConversation[]>([]);
  const appliedToParamRef = useRef<string | null>(null);

  useEffect(() => {
    conversationsRef.current = conversations;
  }, [conversations]);

  const activeConversation = useMemo(
    () => conversations.find((c) => c.id === selectedConvId) ?? null,
    [conversations, selectedConvId]
  );

  const loadConversations = useCallback(async (signal?: AbortSignal) => {
    setIsLoading(true);
    setError(null);
    try {
      const data = await apiFetch<DirectConversation[]>(`${API_ROUTES.messages}/conversations`, {
        locale,
        signal,
      });
      const list = Array.isArray(data) ? data : [];
      setConversations(list);
      setHasLoadedConversations(true);
      setSelectedConvId((prev) => {
        if (prev) return prev;
        if (toParam && user) {
          const matching = list.find(
            (c) => getPeerId(c, user.id).toLowerCase() === toParam.toLowerCase()
          );
          if (matching) return matching.id;
          if (toParam.toLowerCase() !== user.id.toLowerCase()) return null;
        }
        return list[0]?.id ?? null;
      });
      if (user) {
        const computed: Record<string, number> = {};
        for (const conv of list) {
          computed[conv.id] = (conv.messages ?? []).filter((m) => m.senderUserId !== user.id && !m.isRead).length;
        }
        setUnreadCounts(computed);
      }
    } catch (err) {
      if (err instanceof Error && err.name === 'AbortError') return;
      setError(err instanceof Error ? err.message : isEn ? 'Could not load messages.' : 'Mesajlar alınamadı.');
    } finally {
      setIsLoading(false);
    }
  }, [isEn, locale, toParam, user]);

  useEffect(() => {
    if (!user || !toParam || !hasLoadedConversations) return;
    if (appliedToParamRef.current === toParam) return;
    appliedToParamRef.current = toParam;

    if (toParam.toLowerCase() === user.id.toLowerCase()) return;

    const existingConv = conversations.find(
      (c) => getPeerId(c, user.id).toLowerCase() === toParam.toLowerCase()
    );
    if (existingConv) {
      setSelectedConvId(existingConv.id);
      setNewPeerId('');
    } else {
      setSelectedConvId(null);
      setNewPeerId(toParam);
    }
  }, [user, toParam, hasLoadedConversations, conversations]);

  const loadThread = useCallback(
    async (convId: string, q: string, signal?: AbortSignal) => {
      try {
        const qs = q.trim() ? `?q=${encodeURIComponent(q.trim())}` : '';
        const messages = await apiFetch<DirectMessage[]>(
          `${API_ROUTES.messages}/conversations/${convId}${qs}`,
          { locale, signal }
        );
        setThreadMessages(Array.isArray(messages) ? messages : []);
        if (!q.trim()) {
          await apiFetch(`${API_ROUTES.messages}/conversations/${convId}/read`, {
            method: 'POST',
            locale,
          }).catch(() => undefined);
          setUnreadCounts((prev) => ({ ...prev, [convId]: 0 }));
        }
      } catch (err) {
        if (err instanceof Error && err.name === 'AbortError') return;
        const fallback = conversationsRef.current.find((c) => c.id === convId)?.messages ?? [];
        setThreadMessages(fallback.map((m) => ({ ...m, conversationId: convId, attachment: null })));
      }
    },
    [locale]
  );

  useEffect(() => {
    if (!user) {
      setIsLoading(false);
      return;
    }
    const controller = new AbortController();
    void loadConversations(controller.signal);
    return () => controller.abort();
  }, [user, loadConversations]);

  useEffect(() => {
    if (!user || !selectedConvId) {
      setThreadMessages([]);
      return;
    }
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      void loadThread(selectedConvId, threadSearch, controller.signal);
    }, threadSearch ? 220 : 0);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [user, selectedConvId, threadSearch, loadThread]);

  useEffect(() => {
    if (!hubConnection || !user) return;

    const handleReceiveMessage = (message: DirectMessage) => {
      if (!message?.conversationId) return;
      const convId = message.conversationId;
      if (!conversationsRef.current.some((c) => c.id === convId)) {
        void loadConversations();
      }
      if (convId === selectedConvId) {
        setThreadMessages((prev) => (prev.some((m) => m.id === message.id) ? prev : [...prev, message]));
        void apiFetch(`${API_ROUTES.messages}/conversations/${convId}/read`, {
          method: 'POST',
          locale,
        }).catch(() => undefined);
      } else {
        setUnreadCounts((prev) => ({ ...prev, [convId]: (prev[convId] ?? 0) + 1 }));
        setConversations((prev) =>
          prev.map((c) => (c.id === convId ? { ...c, lastMessageAtUtc: message.createdAtUtc } : c))
        );
      }
    };

    const handleTyping = (payload: { senderId?: string; conversationId?: string; isTyping?: boolean }) => {
      if (!payload?.conversationId || payload.senderId === user.id) return;
      const convId = payload.conversationId;
      if (!payload.isTyping) {
        setTypingConvIds((prev) => ({ ...prev, [convId]: false }));
        return;
      }
      setTypingConvIds((prev) => ({ ...prev, [convId]: true }));
      const existing = typingTimeoutsRef.current[convId];
      if (existing) window.clearTimeout(existing);
      typingTimeoutsRef.current[convId] = window.setTimeout(() => {
        setTypingConvIds((prev) => ({ ...prev, [convId]: false }));
      }, 2800);
    };

    const handleMessagesRead = (payload: { conversationId?: string; readerUserId?: string; readAtUtc?: string }) => {
      if (payload?.conversationId === selectedConvId) {
        setThreadMessages((prev) =>
          prev.map((m) => (m.senderUserId === user.id ? { ...m, isRead: true, readAtUtc: payload.readAtUtc ?? m.readAtUtc } : m))
        );
      }
    };

    hubConnection.on('ReceiveDirectMessage', handleReceiveMessage);
    hubConnection.on('ReceiveTyping', handleTyping);
    hubConnection.on('MessagesRead', handleMessagesRead);

    return () => {
      hubConnection.off('ReceiveDirectMessage', handleReceiveMessage);
      hubConnection.off('ReceiveTyping', handleTyping);
      hubConnection.off('MessagesRead', handleMessagesRead);
    };
  }, [hubConnection, loadConversations, locale, selectedConvId, user]);

  useEffect(() => {
    return () => {
      if (pendingPreviewUrl) URL.revokeObjectURL(pendingPreviewUrl);
    };
  }, [pendingPreviewUrl]);

  if (!user) {
    return (
      <EmptyState
        title={isEn ? 'Direct Messages' : 'Özel Mesajlar'}
        hint={isEn ? 'Sign in to chat in real time.' : 'Gerçek zamanlı mesajlaşmak için giriş yapın.'}
        icon="bi-chat-dots"
      />
    );
  }

  const handleDraftChange = (value: string) => {
    setDraftBody(value);
    if (!hubConnection || !activeConversation) return;
    const now = Date.now();
    if (now - lastTypingSentRef.current < 1500) return;
    lastTypingSentRef.current = now;
    const recipientId = getPeerId(activeConversation, user.id);
    void hubConnection.invoke('SendTyping', recipientId, activeConversation.id, true).catch(() => undefined);
  };

  const handleFileSelect = async (event: React.ChangeEvent<HTMLInputElement>) => {
    const selected = event.target.files?.[0];
    if (!selected) return;

    const lower = selected.name.toLowerCase();
    const isAllowedExt = ALLOWED_MESSAGE_ATTACHMENT_EXTS.some((ext) => lower.endsWith(ext));
    if (!isAllowedExt) {
      showToast(
        isEn
          ? 'Allowed types: .png, .jpg, .jpeg, .webp, .txt, .log'
          : 'İzin verilen uzantılar: .png, .jpg, .jpeg, .webp, .txt, .log',
        'warning'
      );
      return;
    }
    if (selected.size > MAX_MESSAGE_ATTACHMENT_BYTES) {
      showToast(isEn ? 'Maximum attachment size is 2 MB.' : 'Maksimum dosya boyutu 2 MB.', 'warning');
      return;
    }

    setIsUploading(true);
    try {
      const formData = new FormData();
      formData.append('file', selected);
      const uploaded = await apiFetch<MessageAttachmentDto>(`${API_ROUTES.messages}/upload`, {
        method: 'POST',
        locale,
        body: formData,
      });
      setPendingAttachment(uploaded);
      if (isImageAttachment(selected.name, selected.type)) {
        if (pendingPreviewUrl) URL.revokeObjectURL(pendingPreviewUrl);
        setPendingPreviewUrl(URL.createObjectURL(selected));
      } else {
        setPendingPreviewUrl(null);
      }
      showToast(isEn ? 'Attachment uploaded.' : 'Dosya eki yüklendi.', 'info');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Upload failed.' : 'Dosya yüklenemedi.', 'danger');
    } finally {
      setIsUploading(false);
      if (fileInputRef.current) fileInputRef.current.value = '';
    }
  };

  const clearPendingAttachment = () => {
    setPendingAttachment(null);
    if (pendingPreviewUrl) {
      URL.revokeObjectURL(pendingPreviewUrl);
      setPendingPreviewUrl(null);
    }
  };

  const handleSendMessage = async (e: React.FormEvent) => {
    e.preventDefault();
    const recipientUserId = activeConversation
      ? getPeerId(activeConversation, user.id)
      : newPeerId.trim();

    if (!recipientUserId || (!draftBody.trim() && !pendingAttachment)) return;

    setIsSending(true);
    try {
      await apiFetch(API_ROUTES.messages, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          recipientUserId,
          body: draftBody.trim() || (pendingAttachment ? `[${pendingAttachment.fileName}]` : ''),
          attachmentId: pendingAttachment?.id ?? null,
        }),
      });
      setDraftBody('');
      clearPendingAttachment();
      setNewPeerId('');
      await loadConversations();
      if (activeConversation) {
        await loadThread(activeConversation.id, threadSearch);
      }
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Message failed.' : 'Mesaj gönderilemedi.', 'danger');
    } finally {
      setIsSending(false);
    }
  };

  const activePeerOnline = activeConversation
    ? onlineUserIds.has(getPeerId(activeConversation, user.id))
    : false;
  const isPeerTyping = activeConversation ? Boolean(typingConvIds[activeConversation.id]) : false;

  return (
    <div className="d-flex flex-column gap-3">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <h1 className="h3 mb-0">{isEn ? 'Real-Time Direct Messages' : 'Gerçek Zamanlı Özel Mesajlar'}</h1>
        <span className={`badge ${hubConnection ? 'mf-badge-clean' : 'text-bg-secondary'}`}>
          <i className={`bi ${hubConnection ? 'bi-broadcast' : 'bi-wifi-off'} me-1`} aria-hidden="true" />
          {hubConnection ? 'SignalR Canlı' : 'REST'}
        </span>
      </div>

      {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadConversations()} />}

      <div className="row g-3">
        <aside className="col-12 col-md-4">
          <div className="mf-surface p-3 d-flex flex-column gap-2 h-100">
            <div className="d-flex justify-content-between align-items-center mb-1">
              <h2 className="h6 mb-0">{isEn ? 'Conversations' : 'Sohbetler'}</h2>
              <button
                type="button"
                className="btn btn-outline-warning btn-sm py-0"
                onClick={() => setSelectedConvId(null)}
              >
                + {isEn ? 'New' : 'Yeni'}
              </button>
            </div>

            {isLoading ? (
              <LoadingSkeleton rows={4} variant="list" />
            ) : conversations.length === 0 ? (
              <p className="small mf-muted mb-0">{isEn ? 'No conversations yet.' : 'Henüz konuşma yok.'}</p>
            ) : (
              <div className="d-flex flex-column gap-1">
                {conversations.map((conv) => {
                  const peerId = getPeerId(conv, user.id);
                  const isOnline = onlineUserIds.has(peerId);
                  const unread = unreadCounts[conv.id] ?? 0;
                  const isActive = conv.id === selectedConvId;
                  return (
                    <button
                      key={conv.id}
                      type="button"
                      onClick={() => setSelectedConvId(conv.id)}
                      className={`btn text-start p-2 rounded border d-flex justify-content-between align-items-center gap-2 ${
                        isActive ? 'mf-elevated border-warning' : 'bg-transparent border-transparent text-body'
                      }`}
                    >
                      <div className="d-flex align-items-center gap-2 min-w-0">
                        <span
                          className={isOnline ? 'mf-online-dot flex-shrink-0' : 'mf-offline-dot flex-shrink-0'}
                          title={isOnline ? 'Online' : 'Offline'}
                        />
                        <div className="min-w-0">
                          <div className="small fw-semibold text-truncate">{getPeerLabel(conv, user.id)}</div>
                          <div className="small mf-muted text-truncate" style={{ fontSize: '0.72rem' }}>
                            {typingConvIds[conv.id]
                              ? isEn ? 'Typing...' : 'Yazıyor...'
                              : new Date(conv.lastMessageAtUtc).toLocaleDateString(isEn ? 'en-US' : 'tr-TR')}
                          </div>
                        </div>
                      </div>
                      {unread > 0 && <span className="badge rounded-pill bg-danger">{unread}</span>}
                    </button>
                  );
                })}
              </div>
            )}
          </div>
        </aside>

        <section className="col-12 col-md-8">
          <div className="mf-surface p-3 d-flex flex-column gap-3" style={{ minHeight: 460 }}>
            {activeConversation ? (
              <>
                <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 pb-2 border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
                  <div className="d-flex align-items-center gap-2">
                    <span className={activePeerOnline ? 'mf-online-dot' : 'mf-offline-dot'} />
                    <div>
                      <div className="fw-semibold small">{getPeerLabel(activeConversation, user.id)}</div>
                      <div className="small mf-muted" style={{ fontSize: '0.74rem' }}>
                        {isPeerTyping
                          ? isEn ? 'Typing...' : 'Yazıyor...'
                          : activePeerOnline
                            ? isEn ? 'Online' : 'Çevrimiçi'
                            : isEn ? 'Offline' : 'Çevrimdışı'}
                      </div>
                    </div>
                  </div>
                  <div style={{ minWidth: 190 }}>
                    <label htmlFor="threadSearchInput" className="visually-hidden">
                      {isEn ? 'Search in thread' : 'Konuşmada ara'}
                    </label>
                    <input
                      id="threadSearchInput"
                      type="search"
                      className="form-control form-control-sm"
                      placeholder={isEn ? 'Search in thread...' : 'Sohbette ara...'}
                      value={threadSearch}
                      onChange={(e) => setThreadSearch(e.target.value)}
                    />
                  </div>
                </div>

                <div className="flex-grow-1 overflow-y-auto d-flex flex-column gap-2 px-1" style={{ maxHeight: 360 }}>
                  {threadMessages.length === 0 ? (
                    <div className="small mf-muted text-center py-4">
                      {isEn ? 'No messages match.' : 'Mesaj bulunamadı.'}
                    </div>
                  ) : (
                    threadMessages.map((msg) => {
                      const isMine = msg.senderUserId === user.id;
                      return (
                        <div
                          key={msg.id}
                          className={`p-2 px-3 rounded-3 small ${
                            isMine ? 'align-self-end mf-badge-accent text-body' : 'align-self-start mf-elevated'
                          }`}
                          style={{ maxWidth: '82%' }}
                        >
                          {!isMine && <div className="fw-semibold mb-1">{msg.senderNameSnapshot}</div>}
                          <div className="mf-prewrap">{msg.body}</div>
                          {msg.attachment && (
                            <div className="mt-2">
                              <AuthenticatedAttachment attachment={msg.attachment} />
                            </div>
                          )}
                          <div className="d-flex justify-content-end align-items-center gap-1 mt-1 mf-muted" style={{ fontSize: '0.68rem' }}>
                            <span>{new Date(msg.createdAtUtc).toLocaleTimeString(isEn ? 'en-US' : 'tr-TR', { hour: '2-digit', minute: '2-digit' })}</span>
                            {isMine && (
                              <span title={msg.isRead ? (isEn ? 'Read' : 'Okundu') : (isEn ? 'Sent' : 'İletildi')} className={msg.isRead ? 'text-info' : ''}>
                                {msg.isRead ? '✓✓' : '✓'}
                              </span>
                            )}
                          </div>
                        </div>
                      );
                    })
                  )}
                </div>
              </>
            ) : (
              <div className="pb-2 border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
                <label htmlFor="newPeerInput" className="form-label small mb-1">
                  {isEn ? 'Start New Conversation (Recipient User ID / GUID)' : 'Yeni Sohbet Başlat (Alıcı Kullanıcı ID / GUID)'}
                </label>
                <input
                  id="newPeerInput"
                  type="text"
                  className="form-control form-control-sm"
                  placeholder="00000000-0000-0000-0000-000000000000"
                  value={newPeerId}
                  onChange={(e) => setNewPeerId(e.target.value)}
                />
              </div>
            )}

            {pendingAttachment && (
              <div className="mf-elevated p-2 d-flex align-items-center justify-content-between gap-2 small">
                <div className="d-flex align-items-center gap-2 min-w-0">
                  {pendingPreviewUrl ? (
                    <img src={pendingPreviewUrl} alt={pendingAttachment.fileName} className="rounded" style={{ width: 42, height: 32, objectFit: 'cover' }} />
                  ) : (
                    <i className="bi bi-file-earmark-text text-info" aria-hidden="true" />
                  )}
                  <span className="text-truncate">{pendingAttachment.fileName} ({formatBytes(pendingAttachment.sizeBytes)})</span>
                </div>
                <button type="button" className="btn-close btn-sm" aria-label={isEn ? 'Remove attachment' : 'Eki kaldır'} onClick={clearPendingAttachment} />
              </div>
            )}

            <form onSubmit={handleSendMessage} className="d-flex gap-2 align-items-center mt-auto pt-2 border-top" style={{ borderColor: 'var(--mf-border)' }}>
              <input
                ref={fileInputRef}
                type="file"
                className="d-none"
                accept=".png,.jpg,.jpeg,.webp,.txt,.log"
                onChange={(e) => void handleFileSelect(e)}
              />
              <button
                type="button"
                className="btn btn-outline-secondary btn-sm flex-shrink-0"
                disabled={isUploading}
                aria-label={isEn ? 'Upload attachment (max 2MB)' : 'Dosya eki yükle (maks 2MB)'}
                onClick={() => fileInputRef.current?.click()}
              >
                {isUploading ? (
                  <span className="spinner-border spinner-border-sm" aria-hidden="true" />
                ) : (
                  <i className="bi bi-paperclip" aria-hidden="true" />
                )}
              </button>
              <label htmlFor="dmBodyInput" className="visually-hidden">
                {isEn ? 'Message' : 'Mesajınız'}
              </label>
              <input
                id="dmBodyInput"
                type="text"
                className="form-control form-control-sm"
                placeholder={isEn ? 'Write a message...' : 'Mesajınızı yazın...'}
                value={draftBody}
                onChange={(e) => handleDraftChange(e.target.value)}
              />
              <button
                type="submit"
                className="btn mf-btn-accent btn-sm flex-shrink-0"
                disabled={isSending || (!activeConversation && !newPeerId.trim()) || (!draftBody.trim() && !pendingAttachment)}
              >
                {isEn ? 'Send' : 'Gönder'}
              </button>
            </form>
          </div>
        </section>
      </div>
    </div>
  );
}

export default function MessagesPage() {
  return (
    <Suspense fallback={<LoadingSkeleton rows={4} variant="list" />}>
      <MessagesPageContent />
    </Suspense>
  );
}
