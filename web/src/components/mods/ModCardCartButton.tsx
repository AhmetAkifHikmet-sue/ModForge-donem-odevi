'use client';

import { useCart } from '@/components/providers/AppProviders';
import type { CartItem } from '@/lib/api/contracts';

interface ModCardCartButtonProps {
  item: CartItem;
  addLabel: string;
  addedLabel: string;
}

export function ModCardCartButton({ item, addLabel, addedLabel }: ModCardCartButtonProps) {
  const { addItem, hasItem, openCart } = useCart();
  const isInCart = hasItem(item.id);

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
