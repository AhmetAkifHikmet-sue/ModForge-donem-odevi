export const API_BASE_URL =
  process.env.NEXT_PUBLIC_API_BASE_URL ?? 'http://localhost:5080';

export const API_ROUTES = {
  auth: {
    register: '/api/v1/auth/register',
    login: '/api/v1/auth/login',
    adminLogin: '/api/v1/admin/auth/login',
    refresh: '/api/v1/auth/refresh',
    devDemoAccounts: '/api/v1/auth/dev-demo-accounts',
  },
  users: {
    me: '/api/v1/users/me',
    publicProfile: '/api/v1/users',
    changePassword: '/api/v1/users/me/change-password',
    twoFactorSetup: '/api/v1/users/me/2fa/setup',
    twoFactorVerify: '/api/v1/users/me/2fa/verify',
    externalAccounts: '/api/v1/users/me/external-accounts',
    apiKeys: '/api/v1/api-keys',
  },
  games: '/api/v1/games',
  mods: '/api/v1/mods',
  myMods: '/api/v1/mods/mine',
  comments: '/api/v1/comments',
  bugs: '/api/v1/bugs',
  searchMods: '/api/v1/search/mods',
  searchSuggestions: '/api/v1/search/suggestions',
  searchAutocomplete: '/api/v1/search/autocomplete',
  searchRandom: '/api/v1/search/random',
  files: '/api/v1/files',
  manager: '/api/v1/manager/v1',
  collections: '/api/v1/collections',
  forum: '/api/v1/forum',
  messages: '/api/v1/messages',
  notifications: '/api/v1/notifications',
  follows: '/api/v1/follows',
  moderation: '/api/v1/moderation',
  reports: '/api/v1/reports',
  dmca: '/api/v1/dmca',
  studio: '/api/v1/studio',
  plans: '/api/v1/plans',
  quotas: '/api/v1/quotas/me',
  donations: '/api/v1/donations',
  checkout: {
    pay: '/api/v1/checkout/pay',
    validatePromo: '/api/v1/checkout/validate-promo',
    checkCompatibility: '/api/v1/checkout/check-compatibility',
  },
  orders: '/api/v1/orders',
  ordersMine: '/api/v1/orders/mine',
  library: '/api/v1/library',
  modpacks: '/api/v1/modpacks',
  wallet: {
    summary: '/api/v1/wallet/summary',
    payout: '/api/v1/wallet/payout',
    analytics: '/api/v1/wallet/analytics',
  },
  creatorPlayers: {
    list: '/api/v1/creator/players',
    notify: '/api/v1/creator/players/notify',
  },
  admin: {
    games: '/api/v1/admin/games',
    mods: '/api/v1/admin/mods',
    users: '/api/v1/admin/users',
    orders: '/api/v1/admin/monetization/orders',
    payouts: '/api/v1/admin/monetization/payouts',
    promos: '/api/v1/admin/monetization/promos',
  },
  audit: {
    logs: '/api/v1/audit/logs',
    summary: '/api/v1/audit/summary',
    myActivity: '/api/v1/audit/my-activity',
    exportCsv: '/api/v1/audit/export/csv',
  },
  hubs: {
    notifications: '/hubs/notifications',
  },
} as const;

export const STORAGE_KEYS = {
  accessToken: 'mf_access_token',
  refreshToken: 'mf_refresh_token',
  user: 'mf_user',
  nsfwAccepted: 'mf_nsfw_accepted',
  theme: 'mf_theme',
  cart: 'mf_cart',
  recentMods: 'mf_recent_mods',
} as const;

export const ALLOWED_MESSAGE_ATTACHMENT_EXTS = [
  '.png',
  '.jpg',
  '.jpeg',
  '.webp',
  '.txt',
  '.log',
] as const;

export const MAX_MESSAGE_ATTACHMENT_BYTES = 2 * 1024 * 1024;
