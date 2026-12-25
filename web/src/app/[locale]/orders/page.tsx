'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useCallback, useEffect, useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { EmptyState, ErrorAlert, LoadingSkeleton } from '@/components/ui/StateViews';
import { apiFetch, formatPrice, getStoredAccessToken } from '@/lib/api/apiClient';
import { API_BASE_URL, API_ROUTES } from '@/lib/api/constants';
import type { OrderDto, PagedResponse, ProblemDetails } from '@/lib/api/contracts';
import { extractFilenameFromDisposition } from '@/lib/playerHelpers';

function getOrderStatusMeta(status: number, isEn: boolean): { label: string; cls: string } {
  switch (status) {
    case 1:
      return { label: isEn ? 'Pending' : 'Beklemede', cls: 'text-bg-warning' };
    case 2:
      return { label: isEn ? 'Paid' : 'Ödendi', cls: 'mf-badge-clean' };
    case 3:
      return { label: isEn ? 'Failed' : 'Başarısız', cls: 'text-bg-danger' };
    case 4:
      return { label: isEn ? 'Refunded' : 'İade Edildi', cls: 'text-bg-danger' };
    case 5:
      return { label: isEn ? 'Cancelled' : 'İptal', cls: 'text-bg-secondary' };
    default:
      return { label: String(status), cls: 'text-bg-secondary' };
  }
}

export default function OrdersPage() {
  const params = useParams<{ locale: string }>();
  const locale = params.locale === 'en' ? 'en' : 'tr';
  const isEn = locale === 'en';
  const { user, showToast } = useAppAuth();

  const [orders, setOrders] = useState<OrderDto[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [downloadingOrderId, setDownloadingOrderId] = useState<string | null>(null);
  const [printableOrder, setPrintableOrder] = useState<OrderDto | null>(null);

  useEffect(() => {
    if (!printableOrder) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setPrintableOrder(null);
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [printableOrder]);

  const handleDownloadReceipt = async (order: OrderDto) => {
    setDownloadingOrderId(order.id);
    try {
      const token = getStoredAccessToken();
      const response = await fetch(
        `${API_BASE_URL}${API_ROUTES.orders}/${encodeURIComponent(order.id)}/receipt`,
        {
          headers: {
            'Accept-Language': locale,
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
          },
          cache: 'no-store',
        }
      );

      if (!response.ok) {
        const problem = (await response.json().catch(() => null)) as ProblemDetails | null;
        throw new Error(
          problem?.detail ??
            problem?.title ??
            (isEn
              ? `Could not download receipt (${response.status}).`
              : `Makbuz indirilemedi (${response.status}).`)
        );
      }

      const fallbackName = `receipt-${(order.orderNumber || order.id.slice(0, 8)).replace(/[^a-zA-Z0-9_-]/g, '')}.txt`;
      const fileName = extractFilenameFromDisposition(
        response.headers.get('Content-Disposition'),
        fallbackName
      );

      const blob = await response.blob();
      const objectUrl = URL.createObjectURL(blob);
      const anchor = document.createElement('a');
      anchor.href = objectUrl;
      anchor.download = fileName;
      document.body.appendChild(anchor);
      anchor.click();
      anchor.remove();
      window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);

      showToast(
        isEn ? `${fileName} downloaded.` : `${fileName} indirildi.`,
        'success'
      );
    } catch (err) {
      showToast(
        err instanceof Error
          ? err.message
          : isEn
            ? 'Receipt download failed.'
            : 'Makbuz indirme başarısız oldu.',
        'danger'
      );
    } finally {
      setDownloadingOrderId(null);
    }
  };

  const loadOrders = useCallback(async (signal?: AbortSignal) => {
    setIsLoading(true);
    setError(null);
    try {
      const data = await apiFetch<PagedResponse<OrderDto>>(API_ROUTES.ordersMine, { locale, signal });
      setOrders(Array.isArray(data?.items) ? data.items : []);
    } catch (err) {
      if (err instanceof Error && err.name === 'AbortError') return;
      setError(err instanceof Error ? err.message : isEn ? 'Could not load orders.' : 'Siparişler yüklenemedi.');
    } finally {
      setIsLoading(false);
    }
  }, [locale, isEn]);

  useEffect(() => {
    if (!user) {
      setIsLoading(false);
      return;
    }
    const controller = new AbortController();
    void loadOrders(controller.signal);
    return () => controller.abort();
  }, [user, loadOrders]);

  if (!user) {
    return (
      <EmptyState
        title={isEn ? 'My Orders' : 'Siparişlerim'}
        hint={isEn ? 'Sign in to inspect your order history and receipts.' : 'Sipariş geçmişinizi ve makbuzları görmek için giriş yapın.'}
        icon="bi-receipt"
      />
    );
  }

  return (
    <div className="d-flex flex-column gap-4">
      <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
        <div>
          <h1 className="h3 mb-0">{isEn ? 'Order History' : 'Sipariş Geçmişim'}</h1>
          <p className="small mf-muted mb-0">
            {isEn ? 'Promo discounts, card last 4 digits, transaction refs and refund details.' : 'Kupon indirimleri, kart son 4 hane, işlem referansı ve iade bilgileri.'}
          </p>
        </div>
        <Link href={`/${locale}/library`} className="btn btn-outline-secondary btn-sm">
          <i className="bi bi-collection-play me-1" aria-hidden="true" />
          {isEn ? 'My Library' : 'Kütüphanem'}
        </Link>
      </div>

      {error && <ErrorAlert title={isEn ? 'Error' : 'Hata'} message={error} onRetry={() => void loadOrders()} />}

      {isLoading ? (
        <LoadingSkeleton rows={4} variant="list" />
      ) : orders.length === 0 ? (
        <EmptyState
          title={isEn ? 'No orders yet' : 'Henüz siparişiniz yok'}
          hint={isEn ? 'Completed purchases will appear here with receipts.' : 'Tamamladığınız satın alımlar makbuzlarıyla burada listelenir.'}
          icon="bi-receipt-cutoff"
        />
      ) : (
        <div className="d-flex flex-column gap-3">
          {orders.map((order) => {
            const statusMeta = getOrderStatusMeta(order.status, isEn);
            return (
              <article key={order.id} className="mf-surface p-4 d-flex flex-column gap-3">
                <div className="d-flex flex-wrap justify-content-between align-items-start gap-2">
                  <div>
                    <div className="d-flex flex-wrap align-items-center gap-2 mb-1">
                      <strong className="font-monospace">{order.orderNumber ?? order.id.slice(0, 8)}</strong>
                      <span className={`badge ${statusMeta.cls}`}>{statusMeta.label}</span>
                      {order.promoCode && (
                        <span className="badge mf-badge-accent">
                          <i className="bi bi-ticket-perforated me-1" aria-hidden="true" />
                          {order.promoCode}
                        </span>
                      )}
                    </div>
                    <div className="small mf-muted">
                      {new Date(order.createdAtUtc).toLocaleString(isEn ? 'en-US' : 'tr-TR')}
                      {order.cardLast4 && ` • ${order.cardBrand ?? 'CARD'} •••• ${order.cardLast4}`}
                    </div>
                  </div>
                  <div className="text-md-end">
                    <div className="fs-5 fw-bold text-warning">{formatPrice(order.totalCents, locale)}</div>
                    {order.discountCents > 0 && (
                      <div className="small text-success">
                        {isEn ? 'Saved' : 'İndirim'}: -{formatPrice(order.discountCents, locale)}
                      </div>
                    )}
                  </div>
                </div>

                {order.paymentReference && (
                  <div className="small mf-muted">
                    PaymentRef: <code>{order.paymentReference}</code>
                  </div>
                )}

                {order.items && order.items.length > 0 && (
                  <ul className="list-group list-group-flush border-top border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
                    {order.items.map((item) => (
                      <li key={item.id} className="list-group-item bg-transparent px-0 py-2 d-flex justify-content-between small">
                        <span>{item.titleSnapshot}</span>
                        <span>{formatPrice(item.unitPriceCents, locale)}</span>
                      </li>
                    ))}
                  </ul>
                )}

                {(order.refundReason || order.refundedAtUtc) && (
                  <div className="alert alert-danger py-2 px-3 small mb-0">
                    <strong>{isEn ? 'Refund Details:' : 'İade Bilgisi:'}</strong>{' '}
                    {order.refundReason ?? (isEn ? 'Order refunded.' : 'Sipariş iade edildi.')}
                    {order.refundedAtUtc && (
                      <span className="ms-2 mf-muted">
                        ({new Date(order.refundedAtUtc).toLocaleString(isEn ? 'en-US' : 'tr-TR')})
                      </span>
                    )}
                  </div>
                )}

                <div className="d-flex flex-wrap justify-content-end gap-2 pt-2 border-top mf-no-print" style={{ borderColor: 'var(--mf-border)' }}>
                  <button
                    type="button"
                    className="btn btn-outline-info btn-sm"
                    disabled={downloadingOrderId === order.id}
                    onClick={() => void handleDownloadReceipt(order)}
                  >
                    {downloadingOrderId === order.id ? (
                      <span className="spinner-border spinner-border-sm me-1" aria-hidden="true" />
                    ) : (
                      <i className="bi bi-file-earmark-arrow-down me-1" aria-hidden="true" />
                    )}
                    {isEn ? 'Download Receipt (.txt)' : 'Makbuz İndir (.txt)'}
                  </button>
                  <button
                    type="button"
                    className="btn btn-outline-light btn-sm"
                    onClick={() => setPrintableOrder(order)}
                  >
                    <i className="bi bi-printer me-1" aria-hidden="true" />
                    {isEn ? 'Print / PDF' : 'Yazdır / PDF'}
                  </button>
                </div>
              </article>
            );
          })}
        </div>
      )}

      {printableOrder && (
        <>
          <div
            className="mf-overlay-backdrop"
            onClick={() => setPrintableOrder(null)}
            aria-hidden="true"
          />
          <div
            className="mf-modal-panel mf-print-area p-4"
            style={{ width: 'min(720px, calc(100vw - 1.5rem))' }}
            role="dialog"
            aria-modal="true"
            aria-labelledby="printable-receipt-title"
          >
            <div className="d-flex justify-content-between align-items-start gap-3 pb-3 border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
              <div>
                <div className="small text-uppercase fw-bold tracking-wide mf-muted">
                  ModForge • {isEn ? 'Official Order Receipt' : 'Resmi Sipariş Makbuzu'}
                </div>
                <h2 id="printable-receipt-title" className="h4 font-monospace mb-1 mt-1">
                  {printableOrder.orderNumber ?? printableOrder.id}
                </h2>
                <div className="small mf-muted">
                  {new Date(printableOrder.createdAtUtc).toLocaleString(isEn ? 'en-US' : 'tr-TR')}
                </div>
              </div>
              <div className="d-flex align-items-center gap-2">
                <span className={`badge ${getOrderStatusMeta(printableOrder.status, isEn).cls}`}>
                  {getOrderStatusMeta(printableOrder.status, isEn).label}
                </span>
                <button
                  type="button"
                  className="btn-close mf-no-print"
                  aria-label={isEn ? 'Close receipt' : 'Makbuzu kapat'}
                  onClick={() => setPrintableOrder(null)}
                />
              </div>
            </div>

            <div className="row g-3 py-3 small border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
              <div className="col-12 col-sm-6">
                <div className="mf-muted">{isEn ? 'Buyer' : 'Alıcı'}</div>
                <div className="fw-semibold">{user.displayName}</div>
                <div className="mf-muted">{user.email}</div>
              </div>
              <div className="col-12 col-sm-6 text-sm-end">
                <div className="mf-muted">{isEn ? 'Payment Method' : 'Ödeme Yöntemi'}</div>
                <div className="fw-semibold">
                  {printableOrder.cardBrand ?? printableOrder.paymentProvider}
                  {printableOrder.cardLast4 ? ` •••• ${printableOrder.cardLast4}` : ''}
                </div>
                {printableOrder.paymentReference && (
                  <div className="font-monospace small mf-muted">
                    {printableOrder.paymentReference}
                  </div>
                )}
              </div>
            </div>

            <div className="table-responsive py-3">
              <table className="table table-sm mb-0 small">
                <thead>
                  <tr>
                    <th scope="col">{isEn ? 'Item' : 'Ürün'}</th>
                    <th scope="col" className="text-end">{isEn ? 'Unit Price' : 'Birim Fiyat'}</th>
                    <th scope="col" className="text-end">{isEn ? 'Net' : 'Net'}</th>
                  </tr>
                </thead>
                <tbody>
                  {(printableOrder.items ?? []).map((item) => (
                    <tr key={item.id}>
                      <td>{item.titleSnapshot}</td>
                      <td className="text-end">{formatPrice(item.unitPriceCents, locale)}</td>
                      <td className="text-end">{formatPrice(item.netPriceCents, locale)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            <div className="border-top pt-3 d-flex flex-column gap-1 small align-items-end" style={{ borderColor: 'var(--mf-border)' }}>
              <div className="d-flex justify-content-between gap-4" style={{ minWidth: 220 }}>
                <span className="mf-muted">{isEn ? 'Subtotal' : 'Ara Toplam'}:</span>
                <span>{formatPrice(printableOrder.subtotalCents, locale)}</span>
              </div>
              {printableOrder.discountCents > 0 && (
                <div className="d-flex justify-content-between gap-4 text-success" style={{ minWidth: 220 }}>
                  <span>
                    {isEn ? 'Discount' : 'İndirim'}
                    {printableOrder.promoCode ? ` (${printableOrder.promoCode})` : ''}:
                  </span>
                  <span>-{formatPrice(printableOrder.discountCents, locale)}</span>
                </div>
              )}
              <div className="d-flex justify-content-between gap-4 fs-6 fw-bold pt-1 border-top" style={{ minWidth: 220, borderColor: 'var(--mf-border)' }}>
                <span>{isEn ? 'Total' : 'Toplam'}:</span>
                <span className="text-warning">{formatPrice(printableOrder.totalCents, locale)}</span>
              </div>
            </div>

            {(printableOrder.refundReason || printableOrder.refundedAtUtc) && (
              <div className="alert alert-danger py-2 px-3 small mt-3 mb-0">
                <strong>{isEn ? 'Refund Note:' : 'İade Notu:'}</strong>{' '}
                {printableOrder.refundReason ?? (isEn ? 'Order refunded.' : 'Sipariş iade edildi.')}
              </div>
            )}

            <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 pt-3 mt-3 border-top" style={{ borderColor: 'var(--mf-border)' }}>
              <span className="small mf-muted">
                {isEn
                  ? 'Thank you for supporting ModForge creators.'
                  : 'ModForge üreticilerini desteklediğiniz için teşekkür ederiz.'}
              </span>
              <div className="d-flex gap-2 mf-no-print">
                <button
                  type="button"
                  className="btn btn-outline-secondary btn-sm"
                  onClick={() => setPrintableOrder(null)}
                >
                  {isEn ? 'Close' : 'Kapat'}
                </button>
                <button
                  type="button"
                  className="btn mf-btn-accent btn-sm"
                  onClick={() => window.print()}
                >
                  <i className="bi bi-printer me-1" aria-hidden="true" />
                  {isEn ? 'Print' : 'Yazdır'}
                </button>
              </div>
            </div>
          </div>
        </>
      )}
    </div>
  );
}
