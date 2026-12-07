import type { ConnectionConfig } from './types/api';

export const DEFAULT_CONFIG: ConnectionConfig = {
    apiBaseUrl: import.meta.env.VITE_API_URL || 'http://localhost:8080',
    notificationBaseUrl: import.meta.env.VITE_NOTIFICATION_URL || 'http://localhost:8081/notification',
};
