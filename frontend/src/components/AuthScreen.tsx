import { AlertCircle, KeyRound, Server } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import type { ConnectionConfig } from '../types/api';
import { DEFAULT_CONFIG } from '../config';

interface AuthScreenProps {
  config: ConnectionConfig;
  onUpdateConfig: (next: ConnectionConfig) => void;
  onSubmitAuth: (username: string, password: string) => Promise<void>;
  loading: boolean;
  error: string | null;
}

export function AuthScreen({
  config,
  onUpdateConfig,
  onSubmitAuth,
  loading,
  error,
}: AuthScreenProps) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showServerConfig, setShowServerConfig] = useState(false);
  const [localError, setLocalError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setLocalError(null);
    if (!username.trim() || !password.trim()) {
      setLocalError('Введите имя пользователя и пароль.');
      return;
    }
    await onSubmitAuth(username.trim(), password);
  };

  const displayError = localError || error;

  return (
    <div className="min-h-screen bg-slate-50 flex flex-col justify-center py-12 px-4 sm:px-6 lg:px-8">
      <div className="max-w-[960px] w-full mx-auto grid grid-cols-1 lg:grid-cols-12 gap-8 items-stretch">
        {/* Left introduction */}
        <div className="lg:col-span-6 bg-slate-900 text-white rounded-xl p-8 sm:p-10 flex flex-col justify-between">
          <div>
            <p className="text-sm font-medium text-slate-300">Система бронирования ресурсов</p>
            <h1 className="mt-3 text-3xl sm:text-4xl font-bold tracking-tight text-balance">
              SlotFlow
            </h1>
            <p className="mt-4 text-base text-slate-300 leading-relaxed max-w-md">
              Удобное бронирование переговорных комнат и оборудования, выбор свободных слотов на 7 дней вперёд, подтверждение визита и мгновенные уведомления об освободившемся времени.
            </p>
          </div>

          <div className="mt-10 pt-6 border-t border-slate-800 space-y-4">
            <div className="grid grid-cols-2 gap-4 text-sm">
              <div>
                <p className="text-slate-400">Расписание</p>
                <p className="mt-1 text-xs text-slate-200">
                  Выбор даты и свободных интервалов на неделю вперёд
                </p>
              </div>
              <div>
                <p className="text-slate-400">Оповещения</p>
                <p className="mt-1 text-xs text-slate-200">
                  Мгновенные уведомления о статусах и освобождении слотов
                </p>
              </div>
            </div>
            <p className="text-xs text-slate-400 leading-relaxed">
              Если бронирование не подтверждено в течение 15 минут после начала слота, оно автоматически отменяется, а время становится доступным для других участников.
            </p>
          </div>
        </div>

        {/* Right sign-in / auto-register card */}
        <div className="lg:col-span-6 bg-white border border-slate-200 rounded-xl p-8 sm:p-10 flex flex-col justify-between">
          <div>
            <div className="flex items-center justify-between gap-4">
              <h2 className="text-xl font-semibold text-slate-900">Вход или регистрация</h2>
              <button
                type="button"
                onClick={() => setShowServerConfig((v) => !v)}
                className="inline-flex items-center gap-1.5 text-xs font-medium text-slate-600 hover:text-slate-900 cursor-pointer whitespace-nowrap"
              >
                <Server className="w-3.5 h-3.5" aria-hidden="true" />
                <span>Настройки подключения</span>
              </button>
            </div>

            <p className="mt-2 text-sm text-slate-600">
              Введите имя пользователя и пароль. Если аккаунт ещё не создан, он будет зарегистрирован автоматически при первом входе.
            </p>

            {showServerConfig && (
              <div className="mt-4 p-4 bg-slate-50 border border-slate-200 rounded-lg space-y-3">
                <div>
                  <label htmlFor="auth-api-url" className="block text-xs font-medium text-slate-700">
                    Адрес основного сервера
                  </label>
                  <input
                    id="auth-api-url"
                    type="url"
                    value={config.apiBaseUrl}
                    onChange={(e) => onUpdateConfig({ ...config, apiBaseUrl: e.target.value })}
                    placeholder={DEFAULT_CONFIG.apiBaseUrl}
                    className="mt-1 w-full px-3 py-1.5 text-sm font-mono bg-white border border-slate-300 rounded-md focus:outline-none focus:ring-2 focus:ring-blue-600"
                  />
                </div>
                <div>
                  <label htmlFor="auth-hub-url" className="block text-xs font-medium text-slate-700">
                    Адрес службы уведомлений
                  </label>
                  <input
                    id="auth-hub-url"
                    type="url"
                    value={config.notificationBaseUrl}
                    onChange={(e) =>
                      onUpdateConfig({ ...config, notificationBaseUrl: e.target.value })
                    }
                    placeholder={DEFAULT_CONFIG.notificationBaseUrl}
                    className="mt-1 w-full px-3 py-1.5 text-sm font-mono bg-white border border-slate-300 rounded-md focus:outline-none focus:ring-2 focus:ring-blue-600"
                  />
                </div>
              </div>
            )}

            <form onSubmit={handleSubmit} className="mt-6 space-y-4">
              <div>
                <label htmlFor="auth-username" className="block text-sm font-medium text-slate-700">
                  Имя пользователя
                </label>
                <input
                  id="auth-username"
                  name="username"
                  type="text"
                  autoComplete="username"
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  placeholder="Например, alexey"
                  className="mt-1.5 w-full px-3.5 py-2.5 text-sm bg-white border border-slate-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-600 focus:border-blue-600"
                />
              </div>

              <div>
                <label htmlFor="auth-password" className="block text-sm font-medium text-slate-700">
                  Пароль
                </label>
                <input
                  id="auth-password"
                  name="password"
                  type="password"
                  autoComplete="current-password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="Введите пароль"
                  className="mt-1.5 w-full px-3.5 py-2.5 text-sm bg-white border border-slate-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-600 focus:border-blue-600"
                />
              </div>

              {displayError && (
                <div
                  role="alert"
                  className="flex items-start gap-2.5 p-3 text-sm text-rose-800 bg-rose-50 border border-rose-200 rounded-lg"
                >
                  <AlertCircle className="w-4 h-4 mt-0.5 shrink-0" aria-hidden="true" />
                  <span>{displayError}</span>
                </div>
              )}

              <button
                type="submit"
                disabled={loading}
                className="w-full inline-flex items-center justify-center gap-2 px-4 py-2.5 text-sm font-medium text-white bg-blue-700 hover:bg-blue-800 disabled:opacity-60 rounded-lg transition-colors cursor-pointer"
              >
                <KeyRound className="w-4 h-4" aria-hidden="true" />
                <span>{loading ? 'Выполняется вход...' : 'Войти'}</span>
              </button>
            </form>
          </div>

          <p className="mt-6 pt-5 border-t border-slate-200 text-xs text-slate-500">
            Для работы приложения убедитесь, что сервер бронирования доступен по адресу в настройках подключения.
          </p>
        </div>
      </div>
    </div>
  );
}
