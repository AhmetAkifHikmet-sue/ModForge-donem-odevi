import { STORAGE_KEYS } from './api/constants';
import type { CartItem } from './api/contracts';
import type { Locale } from './i18n/dictionaries';

export type CardBrand = 'VISA' | 'MASTERCARD' | 'TROY' | 'UNKNOWN';

export function formatPrice(cents: number, locale: Locale = 'tr'): string {
  if (!Number.isFinite(cents) || cents <= 0) {
    return locale === 'en' ? 'Free' : 'Ücretsiz';
  }
  const amount = (cents / 100).toFixed(2);
  if (locale === 'en') {
    return `$${amount}`;
  }
  return `₺${amount.replace('.', ',')}`;
}

export function stripCardDigits(cardNumber: string): string {
  return cardNumber.replace(/\D/g, '');
}

export function formatCardNumber(cardNumber: string): string {
  const digits = stripCardDigits(cardNumber).slice(0, 16);
  const groups = digits.match(/.{1,4}/g);
  return groups ? groups.join(' ') : '';
}

export function detectCardBrand(cardNumber: string): CardBrand {
  const digits = stripCardDigits(cardNumber);
  if (!digits) return 'UNKNOWN';
  if (digits.startsWith('9792')) return 'TROY';
  if (digits.startsWith('4')) return 'VISA';
  const two = Number.parseInt(digits.slice(0, 2), 10);
  const four = Number.parseInt(digits.slice(0, 4), 10);
  if ((digits.length >= 2 && two >= 51 && two <= 55) || (digits.length >= 4 && four >= 2221 && four <= 2720)) {
    return 'MASTERCARD';
  }
  return 'UNKNOWN';
}

export function passesLuhn(cardNumber: string): boolean {
  const digits = stripCardDigits(cardNumber);
  if (digits.length < 13 || digits.length > 19) return false;
  let sum = 0;
  let shouldDouble = false;
  for (let i = digits.length - 1; i >= 0; i -= 1) {
    let digit = Number.parseInt(digits[i], 10);
    if (Number.isNaN(digit)) return false;
    if (shouldDouble) {
      digit *= 2;
      if (digit > 9) digit -= 9;
    }
    sum += digit;
    shouldDouble = !shouldDouble;
  }
  return sum % 10 === 0;
}

export function uuidv4(): string {
  if (typeof globalThis.crypto !== 'undefined' && typeof globalThis.crypto.randomUUID === 'function') {
    return globalThis.crypto.randomUUID();
  }
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (ch) => {
    const r = Math.floor(Math.random() * 16);
    const v = ch === 'x' ? r : (r & 0x3) | 0x8;
    return v.toString(16);
  });
}

export function loadStoredCart(): CartItem[] {
  if (typeof window === 'undefined') return [];
  try {
    const raw = window.localStorage.getItem(STORAGE_KEYS.cart);
    if (!raw) return [];
    const parsed = JSON.parse(raw) as unknown;
    return Array.isArray(parsed) ? (parsed as CartItem[]) : [];
  } catch {
    return [];
  }
}

export function saveStoredCart(items: CartItem[]): void {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.setItem(STORAGE_KEYS.cart, JSON.stringify(items));
  } catch {
    // Ignore storage quota errors in restricted browsing contexts.
  }
}

export function clearStoredCart(): void {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.removeItem(STORAGE_KEYS.cart);
  } catch {
    // Ignore storage access errors.
  }
}
