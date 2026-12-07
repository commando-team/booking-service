import { RefreshCw, Server } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import type { ConnectionConfig, SignalRConnectionState } from '../types/api';
import { DEFAULT_CONFIG } from '../config';

interface ConnectionSettingsViewProps {
  config: ConnectionConfig;
  signalRState: SignalRConnectionState;
  onSaveConfig: (next: ConnectionConfig) => Promise<void>;
}

const STATE_LABELS: Record<SignalRConnectionState, string> = {
  connected: 'Подключено',
  connecting: 'Подключение…',
  reconnecting: 'Восстановление связи…',
  disconnected: 'Отключено',
};

export function ConnectionSettingsView({
  config,
  signalRState,
  onSaveConfig,
}: ConnectionSettingsViewProps) {
  const [apiBaseUrl, setApiBaseUrl] = useState(config.apiBaseUrl);
  const [notificationBaseUrl, setNotificationBaseUrl] = useState(config.notificationBaseUrl);
  const [saving, setSaving] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);

  const handleSave = async (e: FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setStatusMessage(null);
    try {
      await onSaveConfig({
        apiBaseUrl: apiBaseUrl.trim() || DEFAULT_CONFIG.apiBaseUrl,
        notificationBaseUrl: notificationBaseUrl.trim() || DEFAULT_CONFIG.notificationBaseUrl,
      });
      setStatusMessage('Настройки подключения сохранены. Соединение обновлено.');
    } catch (err) {
      setStatusMessage(err instanceof Error ? err.message : 'Не удалось применить настройки.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="max-w-3xl space-y-6">
      <section className="bg-white border border-slate-200 rounded-xl p-6">
        <div className="flex items-start gap-3">
          <Server className="w-5 h-5 text-slate-700 mt-0.5 shrink-0" aria-hidden="true" />
          <div>
            <h1 className="text-xl font-bold text-slate-900">Настройки подключения</h1>
            <p className="mt-1 text-sm text-slate-600">
              Укажите адреса серверов для работы системы бронирования и службы мгновенных уведомлений.
            </p>
          </div>
        </div>

        <form onSubmit={handleSave} className="mt-6 space-y-5">
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            <div>
              <label htmlFor="cfg-api-url" className="block text-sm font-medium text-slate-700">
                Адрес основного сервера
              </label>
              <input
                id="cfg-api-url"
                type="url"
                value={apiBaseUrl}
                onChange={(e) => setApiBaseUrl(e.target.value)}
                placeholder={DEFAULT_CONFIG.apiBaseUrl}
                className="mt-1.5 w-full px-3.5 py-2 text-sm font-mono bg-white border border-slate-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-600"
              />
            </div>

            <div>
              <label htmlFor="cfg-hub-url" className="block text-sm font-medium text-slate-700">
                Адрес службы уведомлений
              </label>
              <input
                id="cfg-hub-url"
                type="url"
                value={notificationBaseUrl}
                onChange={(e) => setNotificationBaseUrl(e.target.value)}
                placeholder={DEFAULT_CONFIG.notificationBaseUrl}
                className="mt-1.5 w-full px-3.5 py-2 text-sm font-mono bg-white border border-slate-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-600"
              />
            </div>
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3 pt-2">
            <p className="text-xs text-slate-500">
              Служба уведомлений: <span className="font-medium text-slate-800">{STATE_LABELS[signalRState]}</span>
            </p>
            <button
              type="submit"
              disabled={saving}
              className="inline-flex items-center gap-2 px-4 py-2 text-sm font-medium text-white bg-blue-700 hover:bg-blue-800 disabled:opacity-60 rounded-lg cursor-pointer"
            >
              <RefreshCw className={`w-4 h-4 ${saving ? 'animate-spin' : ''}`} aria-hidden="true" />
              <span>Сохранить и переподключить</span>
            </button>
          </div>
        </form>

        {statusMessage && (
          <p role="status" className="mt-4 p-3 text-sm text-slate-800 bg-slate-50 border border-slate-200 rounded-lg">
            {statusMessage}
          </p>
        )}
      </section>
    </div>
  );
}
