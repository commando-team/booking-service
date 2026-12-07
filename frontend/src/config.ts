import type { ConnectionConfig } from './types/api';

// Значение может быть абсолютным (http://localhost:8080) или относительным ("/"):
// относительное достраивается до адреса, с которого открыт сайт. Так один и тот же
// образ работает за ingress на любом IP/домене без пересборки.
function resolveUrl(value: string | undefined, fallback: string): string {
    if (!value) return fallback;
    try {
        return new URL(value, window.location.origin).toString().replace(/\/+$/, '');
    } catch {
        return fallback;
    }
}

export const DEFAULT_CONFIG: ConnectionConfig = {
    apiBaseUrl: resolveUrl(import.meta.env.VITE_API_URL, 'http://localhost:8080'),
    notificationBaseUrl: resolveUrl(import.meta.env.VITE_NOTIFICATION_URL, 'http://localhost:8081/notification'),
};
