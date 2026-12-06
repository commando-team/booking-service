import {
    HubConnection,
    HubConnectionBuilder,
    HubConnectionState,
    LogLevel,
} from '@microsoft/signalr';
import type {
    BookingNotificationMessage,
    ConnectionConfig,
    SignalRConnectionState,
    SlotReleasedMessage,
} from '../types/api';

export interface SignalRCallbacks {
    onStateChange: (state: SignalRConnectionState, errorMessage?: string) => void;
    onBookingCreated: (msg: BookingNotificationMessage) => void;
    onBookingStatusChanged: (msg: BookingNotificationMessage) => void;
    onBookingCancelled: (msg: BookingNotificationMessage) => void;
    onSlotReleased: (msg: SlotReleasedMessage) => void;
    onWaitlistBookingCreated: (msg: BookingNotificationMessage) => void;
}

function buildHubUrl(baseUrl: string): string {
    const clean = baseUrl.trim().replace(/\/+$/, '');
    if (clean.endsWith('/notification')) {
        return clean;
    }
    return `${clean}/notification`;
}

export class NotificationSignalRClient {
    private connection: HubConnection | null = null;
    private callbacks: SignalRCallbacks;

    constructor(callbacks: SignalRCallbacks) {
        this.callbacks = callbacks;
    }

    async connect(config: ConnectionConfig, token: string): Promise<void> {
        await this.disconnect();

        const hubUrl = buildHubUrl(config.notificationBaseUrl);
        this.callbacks.onStateChange('connecting');

        const connection = new HubConnectionBuilder()
            .withUrl(hubUrl, {
                accessTokenFactory: () => token,
            })
            .withAutomaticReconnect([0, 2000, 5000, 10000])
            .configureLogging(LogLevel.Warning)
            .build();

        connection.on('OnBookingCreated', (msg: BookingNotificationMessage) => {
            this.callbacks.onBookingCreated(msg);
        });
        connection.on('OnBookingStatusChanged', (msg: BookingNotificationMessage) => {
            this.callbacks.onBookingStatusChanged(msg);
        });
        connection.on('OnBookingCancelled', (msg: BookingNotificationMessage) => {
            this.callbacks.onBookingCancelled(msg);
        });
        connection.on('OnSlotReleased', (msg: SlotReleasedMessage) => {
            this.callbacks.onSlotReleased(msg);
        });
        connection.on('OnWaitlistBookingCreated', (msg: BookingNotificationMessage) => {
            this.callbacks.onWaitlistBookingCreated(msg);
        });

        connection.onreconnecting(() => {
            this.callbacks.onStateChange('reconnecting');
        });
        connection.onreconnected(() => {
            this.callbacks.onStateChange('connected');
        });
        connection.onclose((err) => {
            this.callbacks.onStateChange(
                'disconnected',
                err ? 'Соединение со службой уведомлений прервано.' : undefined
            );
        });

        this.connection = connection;

        try {
            await connection.start();
            this.callbacks.onStateChange('connected');
        } catch (err) {
            this.callbacks.onStateChange(
                'disconnected',
                'Не удалось подключиться к службе уведомлений.'
            );
            throw err;
        }
    }

    async disconnect(): Promise<void> {
        if (this.connection) {
            const conn = this.connection;
            this.connection = null;
            try {
                if (conn.state !== HubConnectionState.Disconnected) {
                    await conn.stop();
                }
            } catch {
                // ignore stop errors
            }
        }
        this.callbacks.onStateChange('disconnected');
    }

    async subscribeToResource(resourceId: string): Promise<void> {
        if (this.connection && this.connection.state === HubConnectionState.Connected) {
            await this.connection.invoke('SubscribeToResource', resourceId);
        }
    }

    async unsubscribeFromResource(resourceId: string): Promise<void> {
        if (this.connection && this.connection.state === HubConnectionState.Connected) {
            await this.connection.invoke('UnsubscribeFromResource', resourceId);
        }
    }

    async subscribeToUser(userId: string): Promise<void> {
        if (this.connection && this.connection.state === HubConnectionState.Connected) {
            await this.connection.invoke('SubscribeToUser', userId);
        }
    }
}