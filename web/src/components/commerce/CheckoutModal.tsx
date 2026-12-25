'use client';

import Link from 'next/link';
import { useEffect, useMemo, useState } from 'react';
import { useAppAuth, useCart } from '@/components/providers/AppProviders';
import { ApiError, apiFetch, formatPrice } from '@/lib/api/apiClient';
import { API_ROUTES } from '@/lib/api/constants';
import type { CartItem, CheckoutPayRequest, OrderDto, PromoValidationResponse } from '@/lib/api/contracts';
import { detectCardBrand, formatCardNumber, passesLuhn, stripCardDigits, uuidv4 } from '@/lib/commerce';
import type { Locale } from '@/lib/i18n/dictionaries';

interface CheckoutModalProps {
  isOpen: boolean;
  items: CartItem[];
  initialPromoCode?: string;
  clearCartOnSuccess?: boolean;
  locale: Locale;
  onClose: () => void;
  onPaymentSuccess?: () => void;
}

const TEST_CARDS = [
  { label: 'VISA', number: '4532 0151 1283 0366', brand: 'VISA' },
  { label: 'MASTERCARD', number: '5425 2334 3010 9903', brand: 'MASTERCARD' },
  { label: 'TROY', number: '9792 0000 0000 0003', brand: 'TROY' },
] as const;

export function CheckoutModal({
  isOpen,
  items,
  initialPromoCode = '',
  clearCartOnSuccess = false,
  locale,
  onClose,
  onPaymentSuccess,
}: CheckoutModalProps) {
  const { showToast } = useAppAuth();
  const { clearCart } = useCart();

  const [idempotencyKey, setIdempotencyKey] = useState<string>('');
  const [promoCode, setPromoCode] = useState(initialPromoCode);
  const [promoResult, setPromoResult] = useState<PromoValidationResponse | null>(null);
  const [isValidatingPromo, setIsValidatingPromo] = useState(false);

  const [cardHolderName, setCardHolderName] = useState('');
  const [cardNumber, setCardNumber] = useState('');
  const [expiryMonth, setExpiryMonth] = useState('12');
  const [expiryYear, setExpiryYear] = useState(String(new Date().getFullYear() + 2));
  const [cvv, setCvv] = useState('');

  const [isSubmitting, setIsSubmitting] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [isAuthError, setIsAuthError] = useState(false);
  const [receipt, setReceipt] = useState<OrderDto | null>(null);

  const subtotalCents = useMemo(
    () => items.reduce((sum, item) => sum + Math.max(0, item.priceCents), 0),
    [items]
  );

  useEffect(() => {
    if (!isOpen) return;
    setIdempotencyKey(uuidv4());
    setPromoCode(initialPromoCode);
    setPromoResult(null);
    setErrorMessage(null);
    setIsAuthError(false);
    setReceipt(null);
  }, [isOpen, initialPromoCode]);

  useEffect(() => {
    if (!isOpen) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !isSubmitting) onClose();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isOpen, isSubmitting, onClose]);

  const cardBrand = detectCardBrand(cardNumber);
  const rawDigits = stripCardDigits(cardNumber);
  const isLuhnValid = rawDigits.length >= 13 && passesLuhn(rawDigits);

  const discountCents = promoResult?.isValid ? promoResult.discountCents : 0;
  const finalTotalCents = Math.max(0, subtotalCents - discountCents);
  const isEn = locale === 'en';

  if (!isOpen) return null;

  const validatePromo = async (codeOverride?: string) => {
    const code = (codeOverride ?? promoCode).trim().toUpperCase();
    if (!code) {
      setPromoResult(null);
      return;
    }
    setPromoCode(code);
    setIsValidatingPromo(true);
    setErrorMessage(null);
    try {
      const qs = new URLSearchParams({ code, subtotalCents: String(subtotalCents) });
      const res = await apiFetch<PromoValidationResponse>(`${API_ROUTES.checkout.validatePromo}?${qs.toString()}`, {
        locale,
      });
      setPromoResult(res);
      if (res.isValid) {
        showToast(isEn ? `Promo ${res.code} applied!` : `${res.code} kuponu uygulandı!`, 'success');
      }
    } catch (err) {
      setPromoResult({
        isValid: false,
        code,
        discountPercent: 0,
        discountCents: 0,
        totalAfterDiscountCents: subtotalCents,
        errorMessage: err instanceof Error ? err.message : isEn ? 'Invalid promo code.' : 'Kupon kodu geçersiz.',
      });
    } finally {
      setIsValidatingPromo(false);
    }
  };

  const applyTestCard = (sampleNumber: string) => {
    setCardHolderName('ModForge Test User');
    setCardNumber(formatCardNumber(sampleNumber));
    setExpiryMonth('12');
    setExpiryYear(String(new Date().getFullYear() + 3));
    setCvv('123');
    setErrorMessage(null);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);

    if (!isLuhnValid) {
      setErrorMessage(
        isEn ? 'Card number failed Luhn checksum validation.' : 'Kart numarası Luhn doğrulamasından geçemedi.'
      );
      return;
    }
    const monthNum = Number.parseInt(expiryMonth, 10);
    const yearNum = Number.parseInt(expiryYear, 10);
    if (Number.isNaN(monthNum) || monthNum < 1 || monthNum > 12 || Number.isNaN(yearNum) || yearNum < 2024) {
      setErrorMessage(isEn ? 'Enter a valid expiry date.' : 'Geçerli bir son kullanma tarihi girin.');
      return;
    }
    if (!/^\d{3,4}$/.test(cvv.trim())) {
      setErrorMessage(isEn ? 'CVV must be 3 or 4 digits.' : 'CVV 3 veya 4 haneli olmalıdır.');
      return;
    }

    setIsSubmitting(true);
    try {
      const payload: CheckoutPayRequest = {
        items: items.map((item) => ({
          itemType: item.kind === 'modpack' ? 2 : item.kind === 'plan' ? 3 : 1,
          referenceId:
            item.kind === 'modpack'
              ? (item.modPackId ?? item.id)
              : item.kind === 'plan'
                ? (item.planId ?? item.id)
                : (item.modId ?? item.id),
        })),
        cardHolder: cardHolderName.trim(),
        cardNumber: rawDigits,
        expiry: `${String(monthNum).padStart(2, '0')}/${String(yearNum).slice(-2)}`,
        cvv: cvv.trim(),
        promoCode: promoResult?.isValid ? promoResult.code : null,
        idempotencyKey,
      };

      const res = await apiFetch<OrderDto>(API_ROUTES.checkout.pay, {
        method: 'POST',
        locale,
        headers: { 'Idempotency-Key': idempotencyKey },
        body: JSON.stringify(payload),
      });

      setReceipt(res);
      if (clearCartOnSuccess) {
        clearCart();
      }
      onPaymentSuccess?.();
      showToast(isEn ? 'Payment completed successfully!' : 'Ödeme başarıyla tamamlandı!', 'success');
    } catch (err) {
      setIsAuthError(err instanceof ApiError && err.status === 401);
      setErrorMessage(err instanceof Error ? err.message : isEn ? 'Payment failed.' : 'Ödeme işlemi başarısız oldu.');
    } finally {
      setIsSubmitting(false);
    }
  };

  const brandBadgeClass =
    cardBrand === 'VISA'
      ? 'text-bg-primary'
      : cardBrand === 'MASTERCARD'
        ? 'text-bg-warning'
        : cardBrand === 'TROY'
          ? 'text-bg-info'
          : 'text-bg-secondary';

  return (
    <>
      <div className="mf-overlay-backdrop" onClick={() => !isSubmitting && onClose()} aria-hidden="true" />
      <div
        className="mf-modal-panel p-4"
        role="dialog"
        aria-modal="true"
        aria-labelledby="checkoutModalTitle"
      >
        <div className="d-flex justify-content-between align-items-center mb-3 pb-2 border-bottom" style={{ borderColor: 'var(--mf-border)' }}>
          <div>
            <h2 id="checkoutModalTitle" className="h5 mb-0">
              <i className="bi bi-shield-lock text-warning me-2" aria-hidden="true" />
              {isEn ? 'Secure Checkout' : 'Güvenli Ödeme'}
            </h2>
            <div className="small mf-muted">
              Idempotency-Key: <code className="small">{idempotencyKey}</code>
            </div>
          </div>
          <button
            type="button"
            className="btn-close"
            disabled={isSubmitting}
            aria-label={isEn ? 'Close' : 'Kapat'}
            onClick={onClose}
          />
        </div>

        {receipt ? (
          <div className="d-flex flex-column gap-3 py-2">
            <div className="alert alert-success d-flex align-items-start gap-2 mb-0">
              <i className="bi bi-check-circle-fill fs-5" aria-hidden="true" />
              <div>
                <strong className="d-block">{isEn ? 'Order Confirmed!' : 'Siparişiniz Onaylandı!'}</strong>
                <span className="small">
                  {items.some((i) => i.kind === 'plan')
                    ? isEn
                      ? 'Your subscription plan and any purchased items are now active.'
                      : 'Üyelik planınız ve varsa diğer ürünleriniz hesabınıza tanımlandı.'
                    : isEn
                      ? 'Your items are now available in your Library.'
                      : 'Ürünleriniz Kütüphanem sayfasına eklendi.'}
                </span>
              </div>
            </div>
            <div className="mf-elevated p-3 small d-flex flex-column gap-1">
              <div className="d-flex justify-content-between">
                <span className="mf-muted">{isEn ? 'Order Ref' : 'Sipariş Ref'}:</span>
                <code>{receipt.orderNumber ?? receipt.id}</code>
              </div>
              {receipt.paymentReference && (
                <div className="d-flex justify-content-between">
                  <span className="mf-muted">PaymentRef:</span>
                  <code>{receipt.paymentReference}</code>
                </div>
              )}
              {receipt.cardLast4 && (
                <div className="d-flex justify-content-between">
                  <span className="mf-muted">{isEn ? 'Card' : 'Kart'}:</span>
                  <span>{receipt.cardBrand ?? 'CARD'} •••• {receipt.cardLast4}</span>
                </div>
              )}
              <div className="d-flex justify-content-between pt-2 mt-1 border-top" style={{ borderColor: 'var(--mf-border)' }}>
                <span className="fw-semibold">{isEn ? 'Total Paid' : 'Ödenen Tutar'}:</span>
                <span className="fw-bold text-warning">{formatPrice(receipt.totalCents, locale)}</span>
              </div>
            </div>
            <div className="d-flex flex-wrap gap-2 justify-content-end">
              <Link href={`/${locale}/orders`} className="btn btn-outline-secondary btn-sm" onClick={onClose}>
                {isEn ? 'View Orders' : 'Siparişlerim'}
              </Link>
              <Link href={`/${locale}/library`} className="btn mf-btn-accent btn-sm" onClick={onClose}>
                {isEn ? 'Open My Library' : 'Kütüphaneme Git'}
              </Link>
            </div>
          </div>
        ) : (
          <form onSubmit={handleSubmit} className="d-flex flex-column gap-3">
            <div className="mf-elevated p-3">
              <div className="small fw-semibold mb-2">
                {isEn ? `Order Summary (${items.length})` : `Sipariş Özeti (${items.length} ürün)`}
              </div>
              <div className="d-flex flex-column gap-1 small mb-2">
                {items.map((item) => (
                  <div key={item.id} className="d-flex justify-content-between gap-2">
                    <span className="text-truncate">{item.title}</span>
                    <span className="flex-shrink-0">{formatPrice(item.priceCents, locale)}</span>
                  </div>
                ))}
              </div>
              <div className="border-top pt-2 d-flex flex-column gap-1 small" style={{ borderColor: 'var(--mf-border)' }}>
                <div className="d-flex justify-content-between mf-muted">
                  <span>{isEn ? 'Subtotal' : 'Ara Toplam'}</span>
                  <span>{formatPrice(subtotalCents, locale)}</span>
                </div>
                {discountCents > 0 && (
                  <div className="d-flex justify-content-between text-success">
                    <span>{isEn ? 'Promo Discount' : 'Kupon İndirimi'} ({promoResult?.code})</span>
                    <span>-{formatPrice(discountCents, locale)}</span>
                  </div>
                )}
                <div className="d-flex justify-content-between fw-bold fs-6 mt-1">
                  <span>{isEn ? 'Total' : 'Genel Toplam'}</span>
                  <span className="text-warning">{formatPrice(finalTotalCents, locale)}</span>
                </div>
              </div>
            </div>

            <div>
              <label htmlFor="checkoutPromo" className="form-label small mb-1">
                {isEn ? 'Promo Code' : 'Kupon Kodu'}
              </label>
              <div className="input-group input-group-sm">
                <input
                  id="checkoutPromo"
                  type="text"
                  className="form-control text-uppercase"
                  placeholder="MOD10 / HOSGELDIN25"
                  value={promoCode}
                  onChange={(e) => setPromoCode(e.target.value.toUpperCase())}
                />
                <button
                  type="button"
                  className="btn btn-outline-warning"
                  disabled={isValidatingPromo || !promoCode.trim()}
                  onClick={() => void validatePromo()}
                >
                  {isValidatingPromo ? '...' : isEn ? 'Apply' : 'Uygula'}
                </button>
              </div>
              <div className="d-flex flex-wrap gap-2 mt-1 align-items-center">
                <span className="small mf-muted">{isEn ? 'Try:' : 'Örnek:'}</span>
                {['MOD10', 'HOSGELDIN25'].map((sample) => (
                  <button
                    key={sample}
                    type="button"
                    className="badge border-0 mf-badge-accent"
                    onClick={() => void validatePromo(sample)}
                  >
                    {sample}
                  </button>
                ))}
                {promoResult && (
                  <span className={`small ${promoResult.isValid ? 'text-success' : 'text-danger'}`}>
                    {promoResult.errorMessage ?? (promoResult.isValid ? (isEn ? `Applied (-${promoResult.discountPercent}%)!` : `Geçerli kupon (-%${promoResult.discountPercent})!`) : (isEn ? 'Invalid code.' : 'Geçersiz kupon.'))}
                  </span>
                )}
              </div>
            </div>

            <div className="alert alert-info py-2 px-3 small mb-0 d-flex align-items-start gap-2">
              <i className="bi bi-lock-fill flex-shrink-0 mt-1" aria-hidden="true" />
              <span>
                {isEn
                  ? 'PCI-DSS notice: Card numbers are validated locally (Luhn) and processed by the simulated sandbox payment gateway. Raw PAN/CVV values are never stored in the database.'
                  : 'PCI-DSS Notu: Kart numaraları Luhn algoritmasıyla doğrulanır ve simüle edilmiş ödeme geçidine iletilir. Ham kart numarası ve CVV veritabanında saklanmaz.'}
              </span>
            </div>

            <div className="d-flex flex-wrap gap-2 align-items-center">
              <span className="small mf-muted">{isEn ? 'One-click test card:' : 'Tek tık test kartı:'}</span>
              {TEST_CARDS.map((card) => (
                <button
                  key={card.label}
                  type="button"
                  className="btn btn-outline-secondary btn-sm py-0"
                  onClick={() => applyTestCard(card.number)}
                >
                  {card.label}
                </button>
              ))}
            </div>

            {errorMessage && (
              <div className="alert alert-danger py-2 px-3 small mb-0 d-flex flex-wrap justify-content-between align-items-center gap-2" role="alert">
                <span>{errorMessage}</span>
                {isAuthError && (
                  <Link href={`/${locale}/auth/login`} className="btn btn-danger btn-sm py-0" onClick={onClose}>
                    {isEn ? 'Sign In' : 'Tekrar Giriş Yap'}
                  </Link>
                )}
              </div>
            )}

            <div className="row g-2">
              <div className="col-12">
                <label htmlFor="cardHolderName" className="form-label small mb-1">
                  {isEn ? 'Cardholder Name' : 'Kart Üzerindeki İsim'}
                </label>
                <input
                  id="cardHolderName"
                  type="text"
                  className="form-control"
                  value={cardHolderName}
                  onChange={(e) => setCardHolderName(e.target.value)}
                  required
                  autoComplete="cc-name"
                />
              </div>

              <div className="col-12">
                <div className="d-flex justify-content-between align-items-center mb-1">
                  <label htmlFor="cardNumber" className="form-label small mb-0">
                    {isEn ? 'Card Number' : 'Kart Numarası'}
                  </label>
                  <div className="d-flex align-items-center gap-2">
                    <span className={`badge ${brandBadgeClass}`}>{cardBrand}</span>
                    {rawDigits.length >= 13 && (
                      <span className={`small ${isLuhnValid ? 'text-success' : 'text-danger'}`}>
                        <i className={`bi ${isLuhnValid ? 'bi-check-circle' : 'bi-x-circle'} me-1`} aria-hidden="true" />
                        Luhn
                      </span>
                    )}
                  </div>
                </div>
                <input
                  id="cardNumber"
                  type="text"
                  inputMode="numeric"
                  className={`form-control font-monospace ${rawDigits.length >= 13 ? (isLuhnValid ? 'is-valid' : 'is-invalid') : ''}`}
                  placeholder="4532 0151 1283 0366"
                  value={cardNumber}
                  onChange={(e) => setCardNumber(formatCardNumber(e.target.value))}
                  maxLength={19}
                  required
                  autoComplete="cc-number"
                />
              </div>

              <div className="col-4">
                <label htmlFor="expiryMonth" className="form-label small mb-1">
                  {isEn ? 'Month' : 'Ay'}
                </label>
                <input
                  id="expiryMonth"
                  type="number"
                  min={1}
                  max={12}
                  className="form-control"
                  value={expiryMonth}
                  onChange={(e) => setExpiryMonth(e.target.value)}
                  required
                  autoComplete="cc-exp-month"
                />
              </div>
              <div className="col-4">
                <label htmlFor="expiryYear" className="form-label small mb-1">
                  {isEn ? 'Year' : 'Yıl'}
                </label>
                <input
                  id="expiryYear"
                  type="number"
                  min={2024}
                  max={2045}
                  className="form-control"
                  value={expiryYear}
                  onChange={(e) => setExpiryYear(e.target.value)}
                  required
                  autoComplete="cc-exp-year"
                />
              </div>
              <div className="col-4">
                <label htmlFor="cardCvv" className="form-label small mb-1">
                  CVV
                </label>
                <input
                  id="cardCvv"
                  type="text"
                  inputMode="numeric"
                  className="form-control font-monospace"
                  placeholder="123"
                  maxLength={4}
                  value={cvv}
                  onChange={(e) => setCvv(e.target.value.replace(/\D/g, '').slice(0, 4))}
                  required
                  autoComplete="cc-csc"
                />
              </div>
            </div>

            <div className="d-flex justify-content-end gap-2 pt-2">
              <button type="button" className="btn btn-outline-secondary" disabled={isSubmitting} onClick={onClose}>
                {isEn ? 'Cancel' : 'İptal'}
              </button>
              <button type="submit" className="btn mf-btn-accent" disabled={isSubmitting || items.length === 0}>
                {isSubmitting ? (
                  <>
                    <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />
                    {isEn ? 'Processing...' : 'İşleniyor...'}
                  </>
                ) : (
                  <>
                    <i className="bi bi-check2-circle me-2" aria-hidden="true" />
                    {isEn ? `Pay ${formatPrice(finalTotalCents, locale)}` : `${formatPrice(finalTotalCents, locale)} Öde`}
                  </>
                )}
              </button>
            </div>
          </form>
        )}
      </div>
    </>
  );
}
