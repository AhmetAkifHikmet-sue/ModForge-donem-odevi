'use client';

import { useState } from 'react';
import { useAppAuth } from '@/components/providers/AppProviders';
import { apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { AdminPromoDto, OrderDto, PayoutRequestDto } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

function getOrderStatusLabel(status: number, isEn: boolean): { label: string; cls: string } {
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

function getPayoutStatusLabel(status: number, isEn: boolean): { label: string; cls: string } {
  switch (status) {
    case 1:
      return { label: isEn ? 'Pending' : 'Beklemede', cls: 'text-bg-warning' };
    case 2:
      return { label: isEn ? 'Paid' : 'Ödendi', cls: 'mf-badge-clean' };
    case 3:
      return { label: isEn ? 'Rejected' : 'Reddedildi', cls: 'text-bg-danger' };
    default:
      return { label: String(status), cls: 'text-bg-secondary' };
  }
}

interface OrdersTabProps {
  orders: OrderDto[];
  locale: Locale;
  onRefresh: () => Promise<void>;
}

export function AdminOrdersTab({ orders, locale, onRefresh }: OrdersTabProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [refundTargetId, setRefundTargetId] = useState<string | null>(null);
  const [refundReason, setRefundReason] = useState('');
  const [isBusy, setIsBusy] = useState(false);

  const handleRefund = async (orderId: string) => {
    setIsBusy(true);
    try {
      await apiFetch(`${API_ROUTES.admin.orders}/${orderId}/refund`, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          reason: refundReason.trim() || (isEn ? 'Admin atomic refund' : 'Yönetici tarafından atomik iade'),
        }),
      });
      setRefundTargetId(null);
      setRefundReason('');
      await onRefresh();
      showToast(isEn ? 'Order atomically refunded & library license revoked.' : 'Sipariş atomik olarak iade edildi ve lisans iptal edildi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Refund failed.' : 'İade başarısız.', 'danger');
    } finally {
      setIsBusy(false);
    }
  };

  return (
    <div className="mf-surface p-4 d-flex flex-column gap-3">
      <h2 className="h5 mb-0">{isEn ? `Orders & Atomic Refunds (${orders.length})` : `Siparişler & Atomik İade (${orders.length})`}</h2>
      {orders.length === 0 ? (
        <p className="small mf-muted mb-0">{isEn ? 'No orders found.' : 'Kayıtlı sipariş yok.'}</p>
      ) : (
        <div className="table-responsive">
          <table className="table table-sm align-middle mb-0">
            <thead>
              <tr>
                <th>{isEn ? 'Order' : 'Sipariş'}</th>
                <th>{isEn ? 'Buyer' : 'Alıcı'}</th>
                <th>{isEn ? 'Total' : 'Tutar'}</th>
                <th>{isEn ? 'Status' : 'Durum'}</th>
                <th className="text-end">{isEn ? 'Action' : 'İşlem'}</th>
              </tr>
            </thead>
            <tbody>
              {orders.map((order) => {
                const isRefundable = order.status === 2;
                const statusMeta = getOrderStatusLabel(order.status, isEn);
                return (
                  <tr key={order.id}>
                    <td className="small">
                      <code className="d-block">{order.orderNumber}</code>
                      {order.paymentReference && <span className="mf-muted">{order.paymentReference}</span>}
                    </td>
                    <td className="small">
                      <div><code>{order.userId.slice(0, 8)}</code></div>
                      {order.cardLast4 && <span className="mf-muted">{order.cardBrand ?? 'CARD'} •••• {order.cardLast4}</span>}
                    </td>
                    <td className="small fw-semibold">
                      {formatPrice(order.totalCents, locale)}
                      {order.promoCode && <span className="badge mf-badge-accent ms-1">{order.promoCode}</span>}
                    </td>
                    <td>
                      <span className={`badge ${statusMeta.cls}`}>
                        {statusMeta.label}
                      </span>
                    </td>
                    <td className="text-end">
                      {isRefundable && refundTargetId !== order.id && (
                        <button
                          type="button"
                          className="btn btn-outline-danger btn-sm"
                          onClick={() => setRefundTargetId(order.id)}
                        >
                          {isEn ? 'Atomic Refund' : 'Atomik İade'}
                        </button>
                      )}
                      {refundTargetId === order.id && (
                        <div className="d-flex gap-1 justify-content-end align-items-center">
                          <label htmlFor={`ref-${order.id}`} className="visually-hidden">İade nedeni</label>
                          <input
                            id={`ref-${order.id}`}
                            type="text"
                            className="form-control form-control-sm"
                            style={{ maxWidth: 160 }}
                            placeholder={isEn ? 'Reason' : 'İade nedeni'}
                            value={refundReason}
                            onChange={(e) => setRefundReason(e.target.value)}
                          />
                          <button type="button" className="btn btn-danger btn-sm" disabled={isBusy} onClick={() => void handleRefund(order.id)}>
                            {isEn ? 'Confirm' : 'Onayla'}
                          </button>
                          <button type="button" className="btn btn-outline-secondary btn-sm" onClick={() => setRefundTargetId(null)}>
                            ×
                          </button>
                        </div>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

interface PayoutsTabProps {
  payouts: PayoutRequestDto[];
  locale: Locale;
  onRefresh: () => Promise<void>;
}

export function AdminPayoutsTab({ payouts, locale, onRefresh }: PayoutsTabProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [isBusy, setIsBusy] = useState(false);

  const handleResolve = async (id: string, approve: boolean) => {
    setIsBusy(true);
    try {
      await apiFetch(`${API_ROUTES.admin.payouts}/${id}/resolve`, {
        method: 'POST',
        locale,
        body: JSON.stringify({
          approve,
          note: approve
            ? isEn ? 'Approved by admin.' : 'Admin tarafından onaylandı.'
            : isEn ? 'Rejected by admin.' : 'Admin tarafından reddedildi.',
        }),
      });
      await onRefresh();
      showToast(approve ? (isEn ? 'Payout approved.' : 'Ödeme çekimi onaylandı.') : (isEn ? 'Payout rejected.' : 'Ödeme çekimi reddedildi.'));
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Action failed.' : 'İşlem başarısız.', 'danger');
    } finally {
      setIsBusy(false);
    }
  };

  return (
    <div className="mf-surface p-4 d-flex flex-column gap-3">
      <h2 className="h5 mb-0">{isEn ? `Payout Requests (${payouts.length})` : `Ödeme Çekimleri (${payouts.length})`}</h2>
      {payouts.length === 0 ? (
        <p className="small mf-muted mb-0">{isEn ? 'No payout requests.' : 'Bekleyen ödeme çekimi yok.'}</p>
      ) : (
        <div className="table-responsive">
          <table className="table table-sm align-middle mb-0">
            <thead>
              <tr>
                <th>{isEn ? 'Creator' : 'Üretici'}</th>
                <th>{isEn ? 'Destination' : 'Hesap / IBAN'}</th>
                <th>{isEn ? 'Amount' : 'Tutar'}</th>
                <th>{isEn ? 'Status' : 'Durum'}</th>
                <th className="text-end">{isEn ? 'Action' : 'İşlem'}</th>
              </tr>
            </thead>
            <tbody>
              {payouts.map((p) => {
                const isPending = p.payoutStatus === 1;
                const statusMeta = getPayoutStatusLabel(p.payoutStatus, isEn);
                return (
                  <tr key={p.id}>
                    <td className="small"><code>{p.creatorUserId.slice(0, 8)}</code></td>
                    <td className="small font-monospace">{p.payoutDestination ?? '-'}</td>
                    <td className="small fw-semibold text-warning">{formatPrice(Math.abs(p.amountCents), locale)}</td>
                    <td><span className={`badge ${statusMeta.cls}`}>{statusMeta.label}</span></td>
                    <td className="text-end">
                      {isPending && (
                        <div className="d-flex gap-1 justify-content-end">
                          <button type="button" className="btn btn-outline-success btn-sm" disabled={isBusy} onClick={() => void handleResolve(p.id, true)}>
                            {isEn ? 'Approve' : 'Onayla'}
                          </button>
                          <button type="button" className="btn btn-outline-danger btn-sm" disabled={isBusy} onClick={() => void handleResolve(p.id, false)}>
                            {isEn ? 'Reject' : 'Reddet'}
                          </button>
                        </div>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

interface PromosTabProps {
  promos: AdminPromoDto[];
  locale: Locale;
  onRefresh: () => Promise<void>;
}

export function AdminPromosTab({ promos, locale, onRefresh }: PromosTabProps) {
  const { showToast } = useAppAuth();
  const isEn = locale === 'en';
  const [editingId, setEditingId] = useState<string | null>(null);
  const [code, setCode] = useState('');
  const [discountPercent, setDiscountPercent] = useState('10');
  const [maxUses, setMaxUses] = useState('100');
  const [isActive, setIsActive] = useState(true);
  const [isBusy, setIsBusy] = useState(false);

  const resetForm = () => {
    setEditingId(null);
    setCode('');
    setDiscountPercent('10');
    setMaxUses('100');
    setIsActive(true);
  };

  const startEdit = (promo: AdminPromoDto) => {
    setEditingId(promo.id);
    setCode(promo.code);
    setDiscountPercent(String(promo.discountPercent));
    setMaxUses(promo.maxUses ? String(promo.maxUses) : '');
    setIsActive(promo.isActive);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsBusy(true);
    try {
      const payload = {
        code: code.trim().toUpperCase(),
        discountPercent: Number.parseInt(discountPercent, 10) || 10,
        maxUses: maxUses.trim() ? Number.parseInt(maxUses, 10) : null,
        isActive,
      };
      if (editingId) {
        await apiFetch(`${API_ROUTES.admin.promos}/${editingId}`, {
          method: 'PUT',
          locale,
          body: JSON.stringify(payload),
        });
        showToast(isEn ? 'Promo updated.' : 'Kupon güncellendi.');
      } else {
        await apiFetch(API_ROUTES.admin.promos, {
          method: 'POST',
          locale,
          body: JSON.stringify(payload),
        });
        showToast(isEn ? 'Promo created.' : 'Kupon oluşturuldu.');
      }
      resetForm();
      await onRefresh();
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Promo save failed.' : 'Kupon kaydedilemedi.', 'danger');
    } finally {
      setIsBusy(false);
    }
  };

  const handleDelete = async (id: string) => {
    try {
      await apiFetch(`${API_ROUTES.admin.promos}/${id}`, { method: 'DELETE', locale });
      await onRefresh();
      showToast(isEn ? 'Promo deleted.' : 'Kupon silindi.');
    } catch (err) {
      showToast(err instanceof Error ? err.message : isEn ? 'Delete failed.' : 'Silinemedi.', 'danger');
    }
  };

  return (
    <div className="row g-3">
      <div className="col-12 col-lg-4">
        <form onSubmit={handleSubmit} className="mf-surface p-4 d-flex flex-column gap-3">
          <h2 className="h6 mb-0">{editingId ? (isEn ? 'Edit Promo' : 'Kupon Düzenle') : isEn ? 'New Promo Code' : 'Yeni Kupon Oluştur'}</h2>
          <div>
            <label htmlFor="promoCode" className="form-label small">{isEn ? 'Code' : 'Kod'}</label>
            <input id="promoCode" className="form-control form-control-sm text-uppercase" value={code} onChange={(e) => setCode(e.target.value)} required />
          </div>
          <div className="row g-2">
            <div className="col-6">
              <label htmlFor="promoPct" className="form-label small">{isEn ? 'Discount (%)' : 'İndirim (%)'}</label>
              <input id="promoPct" type="number" min={1} max={90} className="form-control form-control-sm" value={discountPercent} onChange={(e) => setDiscountPercent(e.target.value)} required />
            </div>
            <div className="col-6">
              <label htmlFor="promoMax" className="form-label small">{isEn ? 'Max Uses' : 'Limit'}</label>
              <input id="promoMax" type="number" min={1} className="form-control form-control-sm" value={maxUses} onChange={(e) => setMaxUses(e.target.value)} />
            </div>
          </div>
          <div className="form-check form-switch">
            <input id="promoActive" type="checkbox" className="form-check-input" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
            <label htmlFor="promoActive" className="form-check-label small">{isEn ? 'Active' : 'Aktif'}</label>
          </div>
          <div className="d-flex gap-2">
            <button type="submit" className="btn mf-btn-accent btn-sm" disabled={isBusy}>
              {editingId ? (isEn ? 'Update' : 'Güncelle') : isEn ? 'Create' : 'Oluştur'}
            </button>
            {editingId && (
              <button type="button" className="btn btn-outline-secondary btn-sm" onClick={resetForm}>
                {isEn ? 'Cancel' : 'İptal'}
              </button>
            )}
          </div>
        </form>
      </div>
      <div className="col-12 col-lg-8">
        <div className="mf-surface p-4">
          <h2 className="h6 mb-3">{isEn ? `Promo Codes (${promos.length})` : `Kupon Listesi (${promos.length})`}</h2>
          {promos.length === 0 ? (
            <p className="small mf-muted mb-0">{isEn ? 'No promo codes yet.' : 'Kayıtlı kupon yok.'}</p>
          ) : (
            <div className="table-responsive">
              <table className="table table-sm align-middle mb-0">
                <thead>
                  <tr>
                    <th>{isEn ? 'Code' : 'Kod'}</th>
                    <th>%</th>
                    <th>{isEn ? 'Usage' : 'Kullanım'}</th>
                    <th>{isEn ? 'Status' : 'Durum'}</th>
                    <th className="text-end">{isEn ? 'Actions' : 'İşlemler'}</th>
                  </tr>
                </thead>
                <tbody>
                  {promos.map((promo) => (
                    <tr key={promo.id}>
                      <td><code className="fw-bold">{promo.code}</code></td>
                      <td className="small">%{promo.discountPercent}</td>
                      <td className="small">{promo.usedCount} / {promo.maxUses ?? '∞'}</td>
                      <td>
                        <span className={`badge ${promo.isActive ? 'mf-badge-clean' : 'text-bg-secondary'}`}>
                          {promo.isActive ? (isEn ? 'Active' : 'Aktif') : isEn ? 'Off' : 'Pasif'}
                        </span>
                      </td>
                      <td className="text-end">
                        <div className="d-flex gap-1 justify-content-end">
                          <button type="button" className="btn btn-outline-info btn-sm py-0" onClick={() => startEdit(promo)}>{isEn ? 'Edit' : 'Düzenle'}</button>
                          <button type="button" className="btn btn-outline-danger btn-sm py-0" onClick={() => void handleDelete(promo.id)}>{isEn ? 'Delete' : 'Sil'}</button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
