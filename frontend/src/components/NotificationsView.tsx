import { Bell, CheckCheck, Plus, Radio, RefreshCw, Trash2 } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import type {
    GetResourceResponse,
    NotificationEntry,
    NotificationEventType,
    SignalRConnectionState,
} from '../types/api';
import { formatDateTimeRu, formatTimeHHMM } from '../utils/bookingLogic';

interface NotificationsViewProps {
    connectionState: SignalRConnectionState;
    connectionError: string | null;
    currentUserId: string;
    notifications: NotificationEntry[];
    resources: GetResourceResponse[];
    subscribedResourceIds: string[];
    onReconnect: () => Promise<void>;
    onSubscribeToResource: (resourceId: string) => Promise<void>;
    onUnsubscribeFromResource: (resourceId: string) => Promise<void>;
    onSubscribeToUser: (userId: string) => Promise<void>;
    onMarkAllRead: () => void;
    onClearAll: () => void;
    onBookReleasedSlot: (resourceId: string, fromIso?: string) => void;
}

const EVENT_TITLES: Record<NotificationEventType, string> = {
    OnBookingCreated: 'Новое бронирование',
    OnBookingStatusChanged: 'Статус обновлён',
    OnBookingCancelled: 'Бронь отменена',
    OnSlotReleased: 'Слот освободился',
    OnWaitlistBookingCreated: 'Бронь из листа ожидания',
};

export function NotificationsView({
                                      connectionState,
                                      connectionError,
                                      currentUserId,
                                      notifications,
                                      resources,
                                      subscribedResourceIds,
                                      onReconnect,
                                      onSubscribeToResource,
                                      onUnsubscribeFromResource,
                                      onSubscribeToUser,
                                      onMarkAllRead,
                                      onClearAll,
                                      onBookReleasedSlot,
                                  }: NotificationsViewProps) {
    const [customUserId, setCustomUserId] = useState('');
    const [subscribedUsers, setSubscribedUsers] = useState<string[]>([currentUserId]);
    const [subFeedback, setSubFeedback] = useState<string | null>(null);

    const resourceMap = new Map(resources.map((r) => [r.id, r]));

    const handleSubscribeUser = async (e: FormEvent) => {
        e.preventDefault();
        const target = customUserId.trim();
        if (!target) return;
        setSubFeedback(null);
        try {
            await onSubscribeToUser(target);
            setSubscribedUsers((prev) => (prev.includes(target) ? prev : [...prev, target]));
            setCustomUserId('');
            setSubFeedback('Подписка на уведомления участника оформлена.');
        } catch (err) {
            setSubFeedback(err instanceof Error ? err.message : 'Не удалось оформить подписку.');
        }
    };

    const stateMeta: Record<SignalRConnectionState, { label: string; dotClass: string; textClass: string }> = {
        connected: {
            label: 'Канал уведомлений активен',
            dotClass: 'bg-emerald-500',
            textClass: 'text-emerald-700',
        },
        connecting: {
            label: 'Подключение…',
            dotClass: 'bg-amber-500 animate-pulse',
            textClass: 'text-amber-700',
        },
        reconnecting: {
            label: 'Восстановление связи…',
            dotClass: 'bg-amber-500 animate-pulse',
            textClass: 'text-amber-700',
        },
        disconnected: {
            label: 'Нет соединения',
            dotClass: 'bg-rose-500',
            textClass: 'text-rose-700',
        },
    };

    const st = stateMeta[connectionState];

    return (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
            {/* Left column: Subscriptions & Status */}
            <aside className="lg:col-span-4 space-y-6">
                <div className="bg-white border border-slate-200 rounded-xl p-5 space-y-4">
                    <div className="flex items-center justify-between gap-2">
                        <h2 className="text-base font-semibold text-slate-900">Статус уведомлений</h2>
                        <button
                            type="button"
                            onClick={() => onReconnect()}
                            aria-label="Обновить подключение уведомлений"
                            className="p-1.5 text-slate-600 hover:text-slate-900 hover:bg-slate-100 rounded-lg cursor-pointer"
                        >
                            <RefreshCw className="w-4 h-4" aria-hidden="true" />
                        </button>
                    </div>

                    <div className="flex items-center gap-2 text-sm">
                        <span className={`w-2.5 h-2.5 rounded-full ${st.dotClass}`} aria-hidden="true" />
                        <span className={`font-medium ${st.textClass}`}>{st.label}</span>
                    </div>

                    {connectionError && (
                        <p className="text-xs text-rose-700 bg-rose-50 border border-rose-200 rounded-lg p-2.5">
                            {connectionError}
                        </p>
                    )}

                    <div className="pt-3 border-t border-slate-100 text-xs text-slate-600 space-y-1">
                        <p>Личные уведомления по вашим бронированиям включены автоматически.</p>
                        <p>Оповещения об освободившихся слотах приходят всем пользователям.</p>
                    </div>
                </div>

                {/* Resource Subscriptions */}
                <div className="bg-white border border-slate-200 rounded-xl p-5 space-y-3">
                    <h3 className="text-sm font-semibold text-slate-900">
                        Подписки на ресурсы
                    </h3>
                    <p className="text-xs text-slate-500">
                        Получайте мгновенные уведомления при новых бронированиях выбранных комнат и оборудования.
                    </p>

                    {resources.length === 0 ? (
                        <p className="text-xs text-slate-500">Список ресурсов пока пуст.</p>
                    ) : (
                        <div className="space-y-2 max-h-60 overflow-y-auto pr-1">
                            {resources.map((res) => {
                                const active = subscribedResourceIds.includes(res.id);
                                return (
                                    <div
                                        key={res.id}
                                        className="flex items-center justify-between gap-2 py-1.5 border-b border-slate-100 last:border-0"
                                    >
                                        <span className="text-xs font-medium text-slate-800 truncate">{res.name}</span>
                                        <button
                                            type="button"
                                            onClick={() =>
                                                active ? onUnsubscribeFromResource(res.id) : onSubscribeToResource(res.id)
                                            }
                                            className={`px-2.5 py-1 text-xs font-medium rounded-md whitespace-nowrap shrink-0 cursor-pointer ${
                                                active
                                                    ? 'bg-blue-50 text-blue-800 border border-blue-200 hover:bg-blue-100'
                                                    : 'bg-slate-100 text-slate-700 hover:bg-slate-200'
                                            }`}
                                        >
                                            {active ? 'Отписаться' : 'Подписаться'}
                                        </button>
                                    </div>
                                );
                            })}
                        </div>
                    )}
                </div>

                {/* Subscribe to another user */}
                <div className="bg-white border border-slate-200 rounded-xl p-5 space-y-3">
                    <h3 className="text-sm font-semibold text-slate-900">
                        Отслеживание участника
                    </h3>
                    <form onSubmit={handleSubscribeUser} className="flex gap-2">
                        <label htmlFor="sub-user-id" className="sr-only">
                            Идентификатор пользователя
                        </label>
                        <input
                            id="sub-user-id"
                            type="text"
                            value={customUserId}
                            onChange={(e) => setCustomUserId(e.target.value)}
                            placeholder="Идентификатор пользователя..."
                            className="flex-1 min-w-0 px-3 py-1.5 text-xs font-mono bg-slate-50 border border-slate-200 rounded-lg focus:bg-white focus:outline-none focus:ring-2 focus:ring-blue-600"
                        />
                        <button
                            type="submit"
                            aria-label="Подписаться на уведомления участника"
                            className="inline-flex items-center justify-center px-3 py-1.5 text-xs font-medium text-white bg-slate-900 hover:bg-slate-800 rounded-lg shrink-0 cursor-pointer"
                        >
                            <Plus className="w-3.5 h-3.5" aria-hidden="true" />
                        </button>
                    </form>
                    {subFeedback && <p className="text-xs text-slate-600">{subFeedback}</p>}
                    <div className="text-[11px] font-mono text-slate-500 space-y-0.5">
                        {subscribedUsers.map((uid) => (
                            <p key={uid} className="truncate">
                                Участник: {uid}
                            </p>
                        ))}
                    </div>
                </div>
            </aside>

            {/* Right column: Event Feed */}
            <section className="lg:col-span-8 bg-white border border-slate-200 rounded-xl overflow-hidden">
                <div className="p-5 border-b border-slate-200 flex flex-wrap items-center justify-between gap-3">
                    <div>
                        <h1 className="text-lg font-bold text-slate-900">Лента уведомлений</h1>
                        <p className="text-xs text-slate-500">
                            Обновления по вашим бронированиям и освободившиеся слоты
                        </p>
                    </div>

                    <div className="flex items-center gap-2">
                        <button
                            type="button"
                            onClick={onMarkAllRead}
                            disabled={notifications.length === 0}
                            className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 bg-white border border-slate-200 hover:bg-slate-50 disabled:opacity-40 rounded-lg cursor-pointer"
                        >
                            <CheckCheck className="w-3.5 h-3.5" aria-hidden="true" />
                            <span>Прочитать все</span>
                        </button>
                        <button
                            type="button"
                            onClick={onClearAll}
                            disabled={notifications.length === 0}
                            className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 bg-white border border-slate-200 hover:bg-slate-50 disabled:opacity-40 rounded-lg cursor-pointer"
                        >
                            <Trash2 className="w-3.5 h-3.5" aria-hidden="true" />
                            <span>Очистить</span>
                        </button>
                    </div>
                </div>

                {notifications.length === 0 ? (
                    <div className="p-12 text-center">
                        <Bell className="w-8 h-8 text-slate-300 mx-auto" aria-hidden="true" />
                        <p className="mt-3 text-sm font-medium text-slate-800">Пока нет входящих уведомлений</p>
                        <p className="mt-1 text-xs text-slate-500 max-w-md mx-auto">
                            При создании, подтверждении, отмене бронирования или освобождении времени уведомление появится здесь автоматически.
                        </p>
                    </div>
                ) : (
                    <div className="divide-y divide-slate-100">
                        {notifications.map((item) => {
                            const resName = resourceMap.get(item.resourceId)?.name;
                            const isReleased = item.eventType === 'OnSlotReleased';

                            return (
                                <article
                                    key={item.id}
                                    className={`p-5 flex flex-col sm:flex-row sm:items-start justify-between gap-4 ${
                                        item.read ? 'bg-white' : 'bg-blue-50/40'
                                    }`}
                                >
                                    <div className="min-w-0 space-y-1.5">
                                        <div className="flex flex-wrap items-center gap-2 text-xs text-slate-500 tabular-nums">
                      <span className="inline-flex items-center gap-1 font-medium text-slate-800">
                        {isReleased ? (
                            <Radio className="w-3.5 h-3.5 text-blue-700" aria-hidden="true" />
                        ) : (
                            <Bell className="w-3.5 h-3.5 text-slate-600" aria-hidden="true" />
                        )}
                          {EVENT_TITLES[item.eventType]}
                      </span>
                                            <span aria-hidden="true">·</span>
                                            <span>{formatDateTimeRu(item.timestamp)}</span>
                                            {resName && (
                                                <>
                                                    <span aria-hidden="true">·</span>
                                                    <span className="font-medium text-slate-700">{resName}</span>
                                                </>
                                            )}
                                        </div>

                                        <p className="text-sm font-medium text-slate-900">{item.message}</p>

                                        {item.from && item.to && (
                                            <p className="text-xs font-mono text-slate-500 tabular-nums">
                                                Освободившийся слот: {formatTimeHHMM(item.from)}–{formatTimeHHMM(item.to)}
                                            </p>
                                        )}
                                    </div>

                                    {isReleased && (
                                        <button
                                            type="button"
                                            onClick={() => onBookReleasedSlot(item.resourceId, item.from)}
                                            className="px-3.5 py-2 text-xs font-medium text-white bg-blue-700 hover:bg-blue-800 rounded-lg whitespace-nowrap shrink-0 cursor-pointer self-start"
                                        >
                                            Забронировать слот
                                        </button>
                                    )}
                                </article>
                            );
                        })}
                    </div>
                )}
            </section>
        </div>
    );
}