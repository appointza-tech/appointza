export type SocialNetwork =
  | "facebook_page"
  | "instagram"
  | "linkedin"
  | "threads"
  | "bluesky"
  | "x"
  | "tiktok"
  | "youtube"
  | "pinterest";

export const PHASE1_NETWORKS: { id: SocialNetwork; label: string }[] = [
  { id: "facebook_page", label: "Facebook Page" },
  { id: "instagram", label: "Instagram" },
  { id: "linkedin", label: "LinkedIn" },
  { id: "threads", label: "Threads" },
  { id: "bluesky", label: "Bluesky" },
];

export interface SocialAccountDto {
  id: string;
  organisation_id: number;
  network: SocialNetwork | string;
  external_id: string;
  display_name: string;
  handle: string;
  avatar_url: string;
  status: string;
  health: string;
  expiry_warning: boolean;
  access_expires_at?: string | null;
}

export interface SocialOAuthStartRes {
  network: string;
  authorize_url: string;
  state: string;
  sandbox: boolean;
  message: string;
}

export interface SocialMediaAssetDto {
  id: string;
  kind: string;
  public_url: string;
  mime_type: string;
  bytes: number;
  alt_text: string;
}

export interface SocialPostTargetDto {
  id: string;
  social_account_id: string;
  network: string;
  account_name: string;
  body_override?: string | null;
  status: string;
  permalink?: string | null;
  last_error_message?: string | null;
  published_at?: string | null;
}

export interface SocialPostDto {
  id: string;
  body: string;
  status: string;
  scheduled_at?: string | null;
  scheduled_tz: string;
  campaign_tags: string[];
  created_at: string;
  targets: SocialPostTargetDto[];
  media: SocialMediaAssetDto[];
}

export interface SocialPostUpsertReq {
  body: string;
  status: string;
  scheduled_at?: string | null;
  scheduled_tz: string;
  campaign_tags?: string[];
  targets: { social_account_id: string; body_override?: string | null; network_options_json?: string }[];
  media_asset_ids: string[];
  publish_now?: boolean;
}

export interface SocialBookingLinksDto {
  booking_url: string;
  slug: string;
  promo_links: { kind: string; label: string; url: string }[];
}

export interface SocialCaptionLimitDto {
  network: string;
  max_graphemes: number;
  media_required: boolean;
  notes: string;
}

export interface SocialPublishAttemptDto {
  id: number;
  post_target_id: string;
  attempt_no: number;
  started_at: string;
  error_class?: string | null;
  response_excerpt?: string | null;
}
