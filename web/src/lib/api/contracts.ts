export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  traceId?: string;
}

export interface PagedResponse<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface UserProfile {
  id: string;
  userName: string;
  email: string;
  displayName: string;
  bio?: string | null;
  avatarUrl?: string | null;
  preferredLanguage: string;
  showAdultContent: boolean;
  isVerifiedAuthor: boolean;
  isTwoFactorEnabled: boolean;
  roles: string[];
  createdAtUtc: string;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresAtUtc: string;
  user: UserProfile;
}

export interface DevDemoAccount {
  role: string;
  labelTr: string;
  labelEn: string;
  email: string;
  userName: string;
  password: string;
}

export interface DevDemoAccountsResponse {
  standardAccounts: DevDemoAccount[];
  adminAccounts: DevDemoAccount[];
}

export interface ApiKeyResponse {
  id: string;
  name: string;
  prefix: string;
  scopes: string[];
  createdAtUtc: string;
  expiresAtUtc?: string | null;
  lastUsedAtUtc?: string | null;
  isRevoked: boolean;
}

export interface CreatedApiKeyResponse {
  key: ApiKeyResponse;
  plainTextKey: string;
}

export interface GameSummary {
  id: string;
  slug: string;
  name: string;
  description: string;
  coverImageUrl?: string | null;
  genre?: string | null;
  releaseYear?: number | null;
  categoryCount: number;
  versionCount: number;
}

export interface GameCategory {
  id: string;
  slug: string;
  nameTr: string;
  nameEn: string;
  description?: string | null;
  sortOrder: number;
}

export interface GameVersion {
  id: string;
  versionLabel: string;
  isLatest: boolean;
  releasedAtUtc?: string | null;
}

export interface GameTag {
  id: string;
  slug: string;
  labelTr: string;
  labelEn: string;
}

export interface GameDetail {
  id: string;
  slug: string;
  name: string;
  description: string;
  coverImageUrl?: string | null;
  bannerImageUrl?: string | null;
  genre?: string | null;
  developer?: string | null;
  releaseYear?: number | null;
  categories: GameCategory[];
  versions: GameVersion[];
  tags: GameTag[];
}

export interface ModSummary {
  id: string;
  gameSlug: string;
  gameName: string;
  categoryId: string;
  slug: string;
  title: string;
  summary: string;
  authorName: string;
  primaryAuthorId?: string | null;
  thumbnailUrl?: string | null;
  currentVersion: string;
  status: number;
  isAdultContent: boolean;
  isPaid?: boolean;
  priceCents?: number;
  averageRating?: number;
  reviewCount?: number;
  totalDownloads: number;
  uniqueDownloads: number;
  endorsementCount: number;
  tags: string[];
  updatedAtUtc: string;
}

export interface SearchModHit {
  id: string;
  gameSlug: string;
  gameName: string;
  categoryId: string;
  slug: string;
  title: string;
  summary: string;
  authorName: string;
  primaryAuthorId?: string | null;
  thumbnailUrl?: string | null;
  isAdultContent: boolean;
  isPaid?: boolean;
  priceCents?: number;
  averageRating?: number;
  reviewCount?: number;
  uniqueDownloads: number;
  endorsementCount: number;
  trendScore: number;
  tags: string[];
  updatedAtUtc: string;
}

export interface SearchAutocompleteHit {
  id: string;
  slug: string;
  gameSlug: string;
  gameName: string;
  title: string;
  primaryAuthorId?: string | null;
  thumbnailUrl?: string | null;
  isPaid: boolean;
  priceCents: number;
}

export interface ArchiveEntryDto {
  path: string;
  sizeBytes: number;
  compressedSizeBytes: number;
  isDirectory: boolean;
}

export interface ArchivePreviewResponse {
  fileId: string;
  fileName: string;
  format: string;
  totalEntries: number;
  isTruncated: boolean;
  entries: ArchiveEntryDto[];
}

export interface ModFile {
  id: string;
  displayName: string;
  fileName: string;
  version: string;
  category: number;
  description?: string | null;
  changelog?: string | null;
  fileSizeBytes: number;
  sha256Hex: string;
  scanStatus: number;
  downloadCount: number;
  uniqueDownloadCount: number;
  isPrimary: boolean;
  createdAtUtc: string;
}

export interface ModDependency {
  id: string;
  requiredModId?: string | null;
  externalName?: string | null;
  externalUrl?: string | null;
  type: number;
  notes?: string | null;
}

export interface ModConflict {
  id: string;
  conflictingModId?: string | null;
  externalName?: string | null;
  reason: string;
}

export interface ModDetail {
  id: string;
  gameId: string;
  gameSlug: string;
  gameName: string;
  categoryId: string;
  slug: string;
  title: string;
  summary: string;
  descriptionMarkdown: string;
  changelogMarkdown?: string | null;
  installInstructions?: string | null;
  thumbnailUrl?: string | null;
  primaryLanguage: string;
  primaryAuthorId: string;
  authorName: string;
  currentVersion: string;
  status: number;
  isAdultContent: boolean;
  isPaid?: boolean;
  priceCents?: number;
  averageRating?: number;
  reviewCount?: number;
  allowComments: boolean;
  allowBugReports: boolean;
  redistributionPolicy: number;
  permissionsNote?: string | null;
  totalDownloads: number;
  uniqueDownloads: number;
  endorsementCount: number;
  viewCount: number;
  tags: string[];
  compatibleGameVersions: string[];
  files: ModFile[];
  dependencies: ModDependency[];
  conflicts: ModConflict[];
  createdAtUtc: string;
  updatedAtUtc: string;
  publishedAtUtc?: string | null;
}

export interface ModComment {
  id: string;
  modId: string;
  userId: string;
  authorNameSnapshot: string;
  parentCommentId?: string | null;
  body: string;
  rating?: number | null;
  isPinned: boolean;
  isLocked: boolean;
  isAuthorBadge: boolean;
  isVerifiedDownload?: boolean;
  createdAtUtc: string;
}

export interface RatingBreakdownDto {
  averageRating: number;
  reviewCount: number;
  star5: number;
  star4: number;
  star3: number;
  star2: number;
  star1: number;
}

export interface UserScreenshotDto {
  id: string;
  modId: string;
  userId: string;
  authorNameSnapshot: string;
  imageUrl: string;
  caption: string;
  createdAtUtc: string;
}

export interface FollowModStatusResponse {
  followerCount: number;
  isFollowing: boolean;
}

export interface FollowedModDetailDto {
  modId: string;
  gameSlug: string;
  gameName: string;
  modSlug: string;
  title: string;
  thumbnailUrl?: string | null;
  isPaid: boolean;
  priceCents: number;
  averageRating: number;
  reviewCount: number;
  endorsementCount: number;
  updatedAtUtc: string;
}

export interface FollowedAuthorDetailDto {
  userId: string;
  userName: string;
  displayName: string;
  avatarUrl?: string | null;
  isVerifiedAuthor: boolean;
}

export interface FollowDetailsResponse {
  mods: FollowedModDetailDto[];
  authors: FollowedAuthorDetailDto[];
}

export interface PublicUserSummaryDto {
  id: string;
  userName: string;
  displayName: string;
  avatarUrl?: string | null;
  isVerifiedAuthor: boolean;
  isBanned: boolean;
  preferredLanguage: string;
  roles: string[];
  isActive?: boolean;
}

export interface UserBadgeDto {
  id: string;
  userId: string;
  code: string;
  labelTr: string;
  labelEn: string;
  createdAtUtc?: string;
}

export interface AuthorDonationLinkDto {
  id: string;
  authorUserId: string;
  provider: string;
  url: string;
}

export interface RecentlyViewedModItem {
  id: string;
  gameSlug: string;
  gameName: string;
  slug: string;
  title: string;
  thumbnailUrl?: string | null;
  isPaid?: boolean;
  priceCents?: number;
  viewedAt: string;
}

export interface CreateCollectionItemRequest {
  modId: string;
  modFileId: string;
  isRequired: boolean;
  loadOrder: number;
  installNotes?: string | null;
}

export interface CreateCollectionRequest {
  gameSlug: string;
  title: string;
  summary: string;
  gameVersion: string;
  isAdultContent: boolean;
  items: CreateCollectionItemRequest[];
}

export interface BugReport {
  id: string;
  modId: string;
  reporterNameSnapshot: string;
  title: string;
  description: string;
  gameVersion?: string | null;
  modVersion?: string | null;
  status: number;
  createdAtUtc: string;
}

export interface ModCollectionItem {
  id: string;
  modId: string;
  modFileId: string;
  modTitleSnapshot: string;
  pinnedVersion: string;
  isRequired: boolean;
  loadOrder: number;
  installNotes?: string | null;
}

export interface ModCollection {
  id: string;
  gameSlug: string;
  slug: string;
  title: string;
  summary: string;
  curatorNameSnapshot: string;
  isAdultContent: boolean;
  latestRevisionNumber: number;
  downloadCount: number;
  revisions: {
    id: string;
    revisionNumber: number;
    gameVersion: string;
    changelog?: string | null;
    items: ModCollectionItem[];
  }[];
}

export interface ForumCategory {
  id: string;
  slug: string;
  nameTr: string;
  nameEn: string;
  description: string;
  topicCount: number;
}

export interface ForumTopic {
  id: string;
  categoryId: string;
  slug: string;
  title: string;
  body: string;
  authorNameSnapshot: string;
  isPinned: boolean;
  isLocked: boolean;
  viewCount: number;
  replyCount: number;
  createdAtUtc: string;
  posts?: {
    id: string;
    authorNameSnapshot: string;
    body: string;
    createdAtUtc: string;
  }[];
}

export interface MessageAttachmentDto {
  id: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  downloadUrl: string;
}

export interface DirectMessage {
  id: string;
  conversationId: string;
  senderUserId: string;
  senderNameSnapshot: string;
  body: string;
  isRead: boolean;
  readAtUtc?: string | null;
  attachment?: MessageAttachmentDto | null;
  createdAtUtc: string;
}

export interface DirectConversation {
  id: string;
  userAId: string;
  userBId: string;
  lastMessageAtUtc: string;
  messages: Omit<DirectMessage, 'conversationId' | 'attachment'>[];
}

export interface NotificationItem {
  id: string;
  type: string;
  title: string;
  message: string;
  linkUrl?: string | null;
  isRead: boolean;
  createdAtUtc: string;
}

export interface SubscriptionPlan {
  id: string;
  code: string;
  nameTr: string;
  nameEn: string;
  maxSpeedKbps: number;
  maxConcurrentDownloads: number;
  canBulkDownloadCollections: boolean;
  isAdFree: boolean;
  monthlyPriceCents: number;
}

export interface QuotaPolicy {
  planCode: string;
  maxSpeedKbps: number;
  maxConcurrentDownloads: number;
  canBulkDownloadCollections: boolean;
  isAdFree: boolean;
}

export interface ModerationReport {
  id: string;
  targetType: number;
  targetId: string;
  reason: string;
  details?: string | null;
  status: number;
  createdAtUtc: string;
}

export interface DmcaClaim {
  id: string;
  modId?: string | null;
  claimantName: string;
  claimantEmail: string;
  evidenceUrl: string;
  description: string;
  status: number;
  createdAtUtc: string;
}

export interface WalletSummary {
  balancePoints: number;
  recentEntries: {
    id: string;
    deltaPoints: number;
    reason: string;
    createdAtUtc: string;
  }[];
}

export interface CreatorWalletTransaction {
  id: string;
  creatorUserId: string;
  type: number;
  amountCents: number;
  balanceAfterCents: number;
  orderId?: string | null;
  payoutStatus: number;
  payoutDestination?: string | null;
  description: string;
  resolvedAtUtc?: string | null;
  resolutionNote?: string | null;
  createdAtUtc: string;
}

export interface CreatorWalletSummary {
  availableBalanceCents: number;
  pendingPayoutCents: number;
  totalEarnedCents: number;
  totalPaidOutCents: number;
  minPayoutCents: number;
  currency: string;
  recentTransactions: CreatorWalletTransaction[];
}

export type PayoutRequestDto = CreatorWalletTransaction;

export interface WalletAnalyticsPoint {
  date: string;
  grossCents: number;
  creatorShareCents: number;
  saleCount: number;
}

export interface TopModRevenueDto {
  modId: string;
  title: string;
  creatorShareCents: number;
  saleCount: number;
}

export interface WalletAnalytics {
  days: number;
  periodGrossCents: number;
  periodCreatorShareCents: number;
  periodSaleCount: number;
  dailySeries: WalletAnalyticsPoint[];
  topMods: TopModRevenueDto[];
}

export interface ModAnalytics {
  modId: string;
  title: string;
  totalDownloads: number;
  uniqueDownloads: number;
  endorsementCount: number;
  dailyDownloads: {
    date: string;
    totalDownloads: number;
    uniqueDownloads: number;
  }[];
}

export interface CartItem {
  id: string;
  kind: 'mod' | 'modpack' | 'plan';
  modId?: string;
  modPackId?: string;
  planId?: string;
  gameSlug?: string;
  modSlug?: string;
  title: string;
  priceCents: number;
  thumbnailUrl?: string | null;
  authorName?: string | null;
}

export interface CompatibilityIssueDto {
  issueType: string;
  modId: string;
  modTitle: string;
  message: string;
  relatedModId?: string | null;
}

export interface CompatibilityCheckResponse {
  isCompatible: boolean;
  conflicts: CompatibilityIssueDto[];
  missingDependencies: CompatibilityIssueDto[];
  versionMismatches: CompatibilityIssueDto[];
}

export interface PromoValidationResponse {
  isValid: boolean;
  code: string;
  discountPercent: number;
  discountCents: number;
  totalAfterDiscountCents: number;
  errorMessage?: string | null;
}

export interface CheckoutItemRequest {
  itemType: 1 | 2 | 3;
  referenceId: string;
}

export interface CheckoutPayRequest {
  items: CheckoutItemRequest[];
  cardNumber: string;
  cardHolder: string;
  expiry: string;
  cvv: string;
  promoCode?: string | null;
  idempotencyKey?: string | null;
}

export interface OrderItemDto {
  id: string;
  itemType: number;
  referenceId: string;
  titleSnapshot: string;
  creatorUserId: string;
  unitPriceCents: number;
  netPriceCents: number;
  creatorShareCents: number;
  platformFeeCents: number;
}

export interface OrderDto {
  id: string;
  userId: string;
  orderNumber: string;
  status: number;
  currency: string;
  subtotalCents: number;
  discountCents: number;
  totalCents: number;
  platformFeeCents: number;
  creatorShareTotalCents: number;
  promoCode?: string | null;
  paymentProvider: string;
  paymentReference?: string | null;
  cardBrand?: string | null;
  cardLast4?: string | null;
  paidAtUtc?: string | null;
  refundedAtUtc?: string | null;
  refundReason?: string | null;
  createdAtUtc: string;
  items: OrderItemDto[];
}

export type CheckoutPayResponse = OrderDto;

export interface LibraryItemDto {
  id: string;
  modId: string;
  gameSlug?: string | null;
  modSlug?: string | null;
  title?: string | null;
  thumbnailUrl?: string | null;
  orderId: string;
  purchasedAtUtc: string;
  isRevoked: boolean;
  revokedAtUtc?: string | null;
}

export interface ModPackItemDto {
  modId: string;
  slug: string;
  gameSlug: string;
  title: string;
  thumbnailUrl?: string | null;
  priceCents: number;
}

export interface ModPackDto {
  id: string;
  creatorUserId: string;
  slug: string;
  title: string;
  description: string;
  thumbnailUrl?: string | null;
  gameSlug: string;
  discountPercent: number;
  priceCents: number;
  isPublished: boolean;
  items: ModPackItemDto[];
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface CreatorPlayerDto {
  userId: string;
  userName: string;
  displayName: string;
  avatarUrl?: string | null;
  isFollower: boolean;
  ownedModCount: number;
  isOnline: boolean;
}

export interface AdminUserDto {
  id: string;
  userName: string;
  email: string;
  displayName: string;
  preferredLanguage?: string;
  isVerifiedAuthor: boolean;
  isActive: boolean;
  isBanned: boolean;
  bannedUntilUtc?: string | null;
  isDeleted: boolean;
  roles: string[];
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface AdminGameDto {
  id: string;
  slug: string;
  name: string;
  description: string;
  coverImageUrl?: string | null;
  bannerImageUrl?: string | null;
  genre?: string | null;
  developer?: string | null;
  releaseYear?: number | null;
  isActive: boolean;
  isDeleted: boolean;
  categoryCount: number;
  versionCount: number;
  updatedAtUtc: string;
}

export interface AdminModDto {
  id: string;
  gameId: string;
  gameSlug: string;
  gameName: string;
  slug: string;
  title: string;
  summary: string;
  authorName: string;
  primaryAuthorId?: string | null;
  thumbnailUrl?: string | null;
  currentVersion: string;
  status: number;
  isAdultContent: boolean;
  isPaid: boolean;
  priceCents: number;
  averageRating: number;
  reviewCount: number;
  isDeleted: boolean;
  totalDownloads: number;
  fileCount: number;
  updatedAtUtc: string;
}

export interface AdminPromoDto {
  id: string;
  code: string;
  discountPercent: number;
  maxUses?: number | null;
  usedCount: number;
  isActive: boolean;
  expiresAtUtc?: string | null;
  createdAtUtc?: string;
}

export interface AuditLogDto {
  id: string;
  actorUserId: string;
  action: string;
  targetType: string;
  targetId: string;
  summary: string;
  createdAtUtc: string;
}

export type ActivityAuditCategory = 1 | 2 | 3 | 4 | 5;

export interface ActivityAuditLogDto {
  id: string;
  category: ActivityAuditCategory;
  categoryName: string;
  action: string;
  actorUserId?: string | null;
  actorUserName?: string | null;
  actorEmail?: string | null;
  actorRole?: string | null;
  targetType: string;
  targetId: string;
  targetTitle?: string | null;
  summary: string;
  oldValuesJson?: string | null;
  newValuesJson?: string | null;
  amountCents?: number | null;
  currency?: string | null;
  isSuccess: boolean;
  clientIp?: string | null;
  userAgent?: string | null;
  occurredAtUtc: string;
}

export interface ActivityAuditSummaryDto {
  totalEvents: number;
  authSuccessCount: number;
  authFailedCount: number;
  purchaseCount: number;
  totalPurchaseVolumeCents: number;
  changeCount: number;
  downloadCount: number;
  moderationCount: number;
  last24HoursCount: number;
}
