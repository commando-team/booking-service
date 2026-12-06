export enum BookingStatus {
    Pending = 0,
    Confirmed = 1,
    Cancelled = 2,
    AutoCancelled = 3,
}

export type BookingStatusLike = BookingStatus | 'Pending' | 'Confirmed' | 'Cancelled' | 'AutoCancelled' | number;

export interface AuthRequest {
    username: string;
    password: string;
}

export interface AuthResponse {
    token: string;
}

export interface GetBookingResponse {
    id: string;
    resourceId: string;
    userId: string;
    from: string;
    to: string;
    status: BookingStatusLike;
    confirmed: boolean;
}

export interface UserMeResponse {
    id: string;
    username: string;
    bookings: GetBookingResponse[];
}

export interface CreateBookingRequest {
    resourceId: string;
    from: string;
    to: string;
}

export interface BookedTimeSlotResponse {
    bookingId: string;
    from: string;
    to: string;
}

export interface GetResourceResponse {
    id: string;
    name: string;
    ownerId: string;
    bookedSlots: BookedTimeSlotResponse[];
}

export interface GetResourcesFilterQuery {
    Search?: string;
    OwnerId?: string;
    Page?: number;
    PageSize?: number;
}

export interface PagedResult<T> {
    items: T[];
    page: number;
    pageSize: number;
    totalCount: number;
    totalPages: number;
}

export interface CreateResourceRequest {
    name: string;
}

export interface UpdateResourceRequest {
    name: string;
}

export interface ProblemDetails {
    type?: string;
    title?: string;
    status?: number;
    detail?: string;
    instance?: string;
}

export interface BookingNotificationMessage {
    bookingId: string;
    resourceId: string;
    userId: string;
    status: BookingStatusLike;
    message: string;
    timestamp: string;
    correlationId?: string | null;
    traceId?: string | null;
}

export interface SlotReleasedMessage {
    bookingId: string;
    resourceId: string;
    from: string;
    to: string;
    message: string;
    releasedAt: string;
    correlationId?: string | null;
    traceId?: string | null;
}

export interface ConnectionConfig {
    apiBaseUrl: string;
    notificationBaseUrl: string;
}

export type SignalRConnectionState = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

export type NotificationEventType =
    | 'OnBookingCreated'
    | 'OnBookingStatusChanged'
    | 'OnBookingCancelled'
    | 'OnSlotReleased'
    | 'OnWaitlistBookingCreated';

export interface NotificationEntry {
    id: string;
    eventType: NotificationEventType;
    bookingId: string;
    resourceId: string;
    userId?: string;
    status?: BookingStatus;
    from?: string;
    to?: string;
    message: string;
    timestamp: string;
    correlationId?: string | null;
    traceId?: string | null;
    read: boolean;
}