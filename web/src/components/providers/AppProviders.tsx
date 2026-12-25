'use client';

import {
  HubConnection,
  HubConnectionBuilder,
  LogLevel,
} from '@microsoft/signalr';
import { usePathname } from 'next/navigation';
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react';
import { CartDrawer } from '@/components/commerce/CartDrawer';
import { CheckoutModal } from '@/components/commerce/CheckoutModal';
import { apiFetch, getStoredAccessToken } from '@/lib/api/apiClient';
import { API_BASE_URL, API_ROUTES, STORAGE_KEYS } from '@/lib/api/constants';
import type {
  AuthResponse,
  CartItem,
  LibraryItemDto,
  NotificationItem,
  PagedResponse,
  UserProfile,
} from '@/lib/api/contracts';
import { clearStoredCart, loadStoredCart, saveStoredCart } from '@/lib/commerce';
import type { Locale } from '@/lib/i18n/dictionaries';

interface ToastItem {
  id: number;
  message: string;
  variant: 'success' | 'danger' | 'info' | 'warning';
}

interface AuthContextValue {
  user: UserProfile | null;
  accessToken: string | null;
  isHydrated: boolean;
  setSession: (auth: AuthResponse) => void;
  updateUser: (user: UserProfile) => void;
  clearSession: () => void;
  showToast: (message: string, variant?: ToastItem['variant']) => void;
}

interface CartContextValue {
  items: CartItem[];
  isOpen: boolean;
  subtotalCents: number;
  ownedModIds: Set<string>;
  isModOwned: (modId: string) => boolean;
  addItem: (item: CartItem) => void;
  removeItem: (id: string) => void;
  clearCart: () => void;
  hasItem: (id: string) => boolean;
  openCart: () => void;
  closeCart: () => void;
}

interface CheckoutOptions {
  initialPromoCode?: string;
  clearCartOnSuccess?: boolean;
}

interface CheckoutContextValue {
  openCheckout: (items: CartItem[], options?: CheckoutOptions) => void;
  closeCheckout: () => void;
  lastOrderVersion: number;
}

interface RealtimeContextValue {
  hubConnection: HubConnection | null;
  unreadNotificationCount: number;
  recentNotifications: NotificationItem[];
  onlineUserIds: Set<string>;
  refreshNotifications: () => Promise<void>;
  markAllNotificationsRead: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);
const CartContext = createContext<CartContextValue | null>(null);
const CheckoutContext = createContext<CheckoutContextValue | null>(null);
const RealtimeContext = createContext<RealtimeContextValue | null>(null);

export function AppProviders({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const locale: Locale = pathname?.startsWith('/en') ? 'en' : 'tr';

  const [user, setUser] = useState<UserProfile | null>(null);
  const [accessToken, setAccessToken] = useState<string | null>(null);
  const [isHydrated, setIsHydrated] = useState(false);
  const [toasts, setToasts] = useState<ToastItem[]>([]);

  const [cartItems, setCartItems] = useState<CartItem[]>([]);
  const [isCartOpen, setIsCartOpen] = useState(false);
  const [ownedModIds, setOwnedModIds] = useState<Set<string>>(() => new Set());

  const [checkoutOpen, setCheckoutOpen] = useState(false);
  const [checkoutItems, setCheckoutItems] = useState<CartItem[]>([]);
  const [checkoutPromo, setCheckoutPromo] = useState('');
  const [clearCartAfterPay, setClearCartAfterPay] = useState(false);
  const [lastOrderVersion, setLastOrderVersion] = useState(0);

  const [hubConnection, setHubConnection] = useState<HubConnection | null>(null);
  const [recentNotifications, setRecentNotifications] = useState<NotificationItem[]>([]);
  const [unreadNotificationCount, setUnreadNotificationCount] = useState(0);
  const [onlineUserIds, setOnlineUserIds] = useState<Set<string>>(() => new Set());

  useEffect(() => {
    const savedToken = window.localStorage.getItem(STORAGE_KEYS.accessToken);
    const savedUser = window.localStorage.getItem(STORAGE_KEYS.user);
    const savedTheme = window.localStorage.getItem(STORAGE_KEYS.theme) ?? 'dark';
    document.documentElement.setAttribute('data-bs-theme', savedTheme);

    if (savedToken && savedUser) {
      try {
        setAccessToken(savedToken);
        setUser(JSON.parse(savedUser) as UserProfile);
      } catch {
        window.localStorage.removeItem(STORAGE_KEYS.accessToken);
        window.localStorage.removeItem(STORAGE_KEYS.user);
      }
    }

    setCartItems(loadStoredCart());
    setIsHydrated(true);
  }, []);

  const showToast = useCallback((message: string, variant: ToastItem['variant'] = 'success') => {
    const id = Date.now() + Math.floor(Math.random() * 1000);
    setToasts((prev) => [...prev, { id, message, variant }]);
    window.setTimeout(() => {
      setToasts((prev) => prev.filter((item) => item.id !== id));
    }, 3800);
  }, []);

  const setSession = useCallback((auth: AuthResponse) => {
    window.localStorage.setItem(STORAGE_KEYS.accessToken, auth.accessToken);
    window.localStorage.setItem(STORAGE_KEYS.refreshToken, auth.refreshToken);
    window.localStorage.setItem(STORAGE_KEYS.user, JSON.stringify(auth.user));
    setAccessToken(auth.accessToken);
    setUser(auth.user);
  }, []);

  const updateUser = useCallback((nextUser: UserProfile) => {
    window.localStorage.setItem(STORAGE_KEYS.user, JSON.stringify(nextUser));
    setUser(nextUser);
  }, []);

  const clearSession = useCallback(() => {
    window.localStorage.removeItem(STORAGE_KEYS.accessToken);
    window.localStorage.removeItem(STORAGE_KEYS.refreshToken);
    window.localStorage.removeItem(STORAGE_KEYS.user);
    setAccessToken(null);
    setUser(null);
    setOwnedModIds(new Set());
    setRecentNotifications([]);
    setUnreadNotificationCount(0);
    setOnlineUserIds(new Set());
  }, []);

  useEffect(() => {
    const onAuthUpdated = (event: Event) => {
      const detail = (event as CustomEvent<AuthResponse>).detail;
      if (detail?.accessToken && detail?.user) {
        setAccessToken(detail.accessToken);
        setUser(detail.user);
      }
    };
    const onAuthExpired = () => {
      clearSession();
    };
    window.addEventListener('mf:auth-updated', onAuthUpdated);
    window.addEventListener('mf:auth-expired', onAuthExpired);
    return () => {
      window.removeEventListener('mf:auth-updated', onAuthUpdated);
      window.removeEventListener('mf:auth-expired', onAuthExpired);
    };
  }, [clearSession]);

  const addItem = useCallback(
    (item: CartItem) => {
      if (item.kind === 'mod' && item.modId && ownedModIds.has(item.modId)) {
        showToast(
          locale === 'en' ? `${item.title} is already in your library.` : `${item.title} zaten kütüphanenizde var.`,
          'info'
        );
        return;
      }
      setCartItems((prev) => {
        if (prev.some((existing) => existing.id === item.id)) {
          return prev;
        }
        const next = [...prev, item];
        saveStoredCart(next);
        return next;
      });
      showToast(
        locale === 'en' ? `${item.title} added to cart.` : `${item.title} sepete eklendi.`,
        'info'
      );
    },
    [locale, ownedModIds, showToast]
  );

  const isModOwned = useCallback((modId: string) => ownedModIds.has(modId), [ownedModIds]);

  useEffect(() => {
    if (!accessToken) {
      setOwnedModIds(new Set());
      return;
    }

    const controller = new AbortController();
    void apiFetch<LibraryItemDto[]>(API_ROUTES.library, {
      locale,
      signal: controller.signal,
    })
      .then((items) => {
        const owned = new Set(
          (Array.isArray(items) ? items : [])
            .filter((entry) => !entry.isRevoked && Boolean(entry.modId))
            .map((entry) => entry.modId)
        );
        setOwnedModIds(owned);
        if (owned.size > 0) {
          setCartItems((prev) => {
            const filtered = prev.filter((c) => !(c.kind === 'mod' && c.modId && owned.has(c.modId)));
            if (filtered.length !== prev.length) {
              saveStoredCart(filtered);
            }
            return filtered;
          });
        }
      })
      .catch(() => {
        // Keep current state if library request fails or aborts.
      });

    return () => controller.abort();
  }, [accessToken, locale, lastOrderVersion]);

  const removeItem = useCallback((id: string) => {
    setCartItems((prev) => {
      const next = prev.filter((existing) => existing.id !== id);
      saveStoredCart(next);
      return next;
    });
  }, []);

  const clearCart = useCallback(() => {
    setCartItems([]);
    clearStoredCart();
  }, []);

  const hasItem = useCallback(
    (id: string) => cartItems.some((existing) => existing.id === id),
    [cartItems]
  );

  const subtotalCents = useMemo(
    () => cartItems.reduce((sum, item) => sum + Math.max(0, item.priceCents), 0),
    [cartItems]
  );

  const openCheckout = useCallback((itemsToBuy: CartItem[], options?: CheckoutOptions) => {
    setCheckoutItems(itemsToBuy);
    setCheckoutPromo(options?.initialPromoCode ?? '');
    setClearCartAfterPay(Boolean(options?.clearCartOnSuccess));
    setCheckoutOpen(true);
  }, []);

  const closeCheckout = useCallback(() => {
    setCheckoutOpen(false);
  }, []);

  const refreshNotifications = useCallback(async () => {
    if (!getStoredAccessToken()) return;
    try {
      const res = await apiFetch<PagedResponse<NotificationItem>>(
        `${API_ROUTES.notifications}?page=1&pageSize=10`,
        { locale }
      );
      const list = Array.isArray(res.items) ? res.items : [];
      setRecentNotifications(list);
      setUnreadNotificationCount(list.filter((n) => !n.isRead).length);
    } catch {
      // Silently preserve existing state if notifications API is unreachable.
    }
  }, [locale]);

  const markAllNotificationsRead = useCallback(async () => {
    if (!getStoredAccessToken() || unreadNotificationCount === 0) return;
    try {
      await apiFetch(`${API_ROUTES.notifications}/read-all`, { method: 'POST', locale });
      setRecentNotifications((prev) => prev.map((n) => ({ ...n, isRead: true })));
      setUnreadNotificationCount(0);
    } catch {
      // Ignore transient failure when opening bell dropdown.
    }
  }, [locale, unreadNotificationCount]);

  useEffect(() => {
    if (!accessToken) {
      setHubConnection(null);
      return;
    }

    void refreshNotifications();

    const connection = new HubConnectionBuilder()
      .withUrl(`${API_BASE_URL}${API_ROUTES.hubs.notifications}`, {
        accessTokenFactory: () => getStoredAccessToken() ?? '',
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on('notificationReceived', (payload: NotificationItem) => {
      if (!payload) return;
      setRecentNotifications((prev) => {
        if (prev.some((n) => n.id === payload.id)) return prev;
        return [payload, ...prev].slice(0, 10);
      });
      if (!payload.isRead) {
        setUnreadNotificationCount((count) => count + 1);
      }
      showToast(payload.title || (locale === 'en' ? 'New notification' : 'Yeni bildirim'), 'info');
    });

    connection.on('OnlineStatusChanged', (payload: { userId?: string; isOnline?: boolean }) => {
      if (!payload?.userId) return;
      const targetUserId = payload.userId;
      setOnlineUserIds((prev) => {
        const next = new Set(prev);
        if (payload.isOnline) next.add(targetUserId);
        else next.delete(targetUserId);
        return next;
      });
    });

    let isDisposed = false;
    connection
      .start()
      .then(() => {
        if (!isDisposed) setHubConnection(connection);
      })
      .catch(() => {
        // Keep REST fallback functional if SignalR hub is offline.
      });

    return () => {
      isDisposed = true;
      setHubConnection(null);
      void connection.stop();
    };
  }, [accessToken, locale, refreshNotifications, showToast]);

  const authValue = useMemo<AuthContextValue>(
    () => ({ user, accessToken, isHydrated, setSession, updateUser, clearSession, showToast }),
    [user, accessToken, isHydrated, setSession, updateUser, clearSession, showToast]
  );

  const cartValue = useMemo<CartContextValue>(
    () => ({
      items: cartItems,
      isOpen: isCartOpen,
      subtotalCents,
      ownedModIds,
      isModOwned,
      addItem,
      removeItem,
      clearCart,
      hasItem,
      openCart: () => setIsCartOpen(true),
      closeCart: () => setIsCartOpen(false),
    }),
    [cartItems, isCartOpen, subtotalCents, ownedModIds, isModOwned, addItem, removeItem, clearCart, hasItem]
  );

  const checkoutValue = useMemo<CheckoutContextValue>(
    () => ({ openCheckout, closeCheckout, lastOrderVersion }),
    [openCheckout, closeCheckout, lastOrderVersion]
  );

  const realtimeValue = useMemo<RealtimeContextValue>(
    () => ({
      hubConnection,
      unreadNotificationCount,
      recentNotifications,
      onlineUserIds,
      refreshNotifications,
      markAllNotificationsRead,
    }),
    [
      hubConnection,
      unreadNotificationCount,
      recentNotifications,
      onlineUserIds,
      refreshNotifications,
      markAllNotificationsRead,
    ]
  );

  return (
    <AuthContext.Provider value={authValue}>
      <CartContext.Provider value={cartValue}>
        <CheckoutContext.Provider value={checkoutValue}>
          <RealtimeContext.Provider value={realtimeValue}>
            {children}
            <CartDrawer locale={locale} />
            <CheckoutModal
              isOpen={checkoutOpen}
              items={checkoutItems}
              initialPromoCode={checkoutPromo}
              clearCartOnSuccess={clearCartAfterPay}
              locale={locale}
              onClose={closeCheckout}
              onPaymentSuccess={() => setLastOrderVersion((v) => v + 1)}
            />
            <div
              className="toast-container position-fixed bottom-0 end-0 p-3"
              style={{ zIndex: 1100 }}
              aria-live="polite"
            >
              {toasts.map((toast) => (
                <div
                  key={toast.id}
                  className={`toast show align-items-center text-bg-${toast.variant} border-0`}
                  role="status"
                >
                  <div className="d-flex">
                    <div className="toast-body">{toast.message}</div>
                    <button
                      type="button"
                      className="btn-close btn-close-white me-2 m-auto"
                      aria-label={locale === 'en' ? 'Close' : 'Kapat'}
                      onClick={() => setToasts((prev) => prev.filter((t) => t.id !== toast.id))}
                    />
                  </div>
                </div>
              ))}
            </div>
          </RealtimeContext.Provider>
        </CheckoutContext.Provider>
      </CartContext.Provider>
    </AuthContext.Provider>
  );
}

export function useAppAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) {
    throw new Error('useAppAuth must be used inside AppProviders');
  }
  return ctx;
}

export function useCart(): CartContextValue {
  const ctx = useContext(CartContext);
  if (!ctx) {
    throw new Error('useCart must be used inside AppProviders');
  }
  return ctx;
}

export function useCheckout(): CheckoutContextValue {
  const ctx = useContext(CheckoutContext);
  if (!ctx) {
    throw new Error('useCheckout must be used inside AppProviders');
  }
  return ctx;
}

export function useRealtime(): RealtimeContextValue {
  const ctx = useContext(RealtimeContext);
  if (!ctx) {
    throw new Error('useRealtime must be used inside AppProviders');
  }
  return ctx;
}
