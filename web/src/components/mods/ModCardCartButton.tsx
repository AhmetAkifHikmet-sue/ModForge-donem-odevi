'use client';

import Link from 'next/link';
import { useCart } from '@/components/providers/AppProviders';
import type { CartItem } from '@/lib/api/contracts';
import type { Locale } from '@/lib/i18n/dictionaries';

interface ModCardCartButtonProps {
  item: CartItem;
  addLabel: string;
  addedLabel: string;
  ownedLabel: string;
  locale: Locale;
}

export function ModCardCartButton({
  item,
  addLabel,
  addedLabel,
  ownedLabel,
  locale,
}: ModCardCartButtonProps) {
  const { addItem, hasItem, openCart, isModOwned } = useCart();
  const isOwned = Boolean(item.modId && isModOwned(item.modId));
  const isInCart = hasItem(item.id);

  if (isOwned) {
    return (
      <Link
        href={`/${locale}/library`}
        className="badge text-bg-success text-decoration-none py-1 px-2"
        title={ownedLabel}
      >
        <i className="bi bi-check2-circle me-1" aria-hidden="true" />
        <span>{ownedLabel}</span>
      </Link>
    );
  }

  return (
    <button
      type="button"
      className={`btn btn-sm py-0 px-2 ${isInCart ? 'btn-success' : 'mf-btn-accent'}`}
      onClick={() => {
        if (isInCart) {
          openCart();
        } else {
          addItem(item);
        }
      }}
      aria-label={isInCart ? addedLabel : addLabel}
    >
      <i className={`bi ${isInCart ? 'bi-check2' : 'bi-cart-plus'} me-1`} aria-hidden="true" />
      <span>{isInCart ? addedLabel : addLabel}</span>
    </button>
  );
}
