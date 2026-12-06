import { Bell, CalendarCheck, Radio, X } from 'lucide-react';
import type { NotificationEntry, NotificationEventType } from '../types/api';
import { formatTimeHHMM } from '../utils/bookingLogic';

interface ToastStackProps {
    toasts: NotificationEntry[];
    onDismiss: (id: string) => void;
    onActionSlotReleased?: (resourceId: string, fromIso?: string) => void;
}

const EVENT_TITLES: Record<NotificationEventType, string> = {
    OnBookingCreated: 'Новое бронирование',
    OnBookingStatusChanged: 'Статус обновлён',
    OnBookingCancelled: 'Бронь отменена',
    OnSlotReleased: 'Слот освободился',
    OnWaitlistBookingCreated: 'Бронь из листа ожидания',
};

export function ToastStack({ toasts, onDismiss, onActionSlotReleased }: ToastStackProps) {
    if (toasts.length === 0) return null;

    const latest = toasts[0];
    const isBroadcast = latest.eventType === 'OnSlotReleased';

    return (
        <div
            aria-live="polite"
            aria-label="Уведомление"
            className="fixed bottom-4 right-4 z-40 w-[calc(100vw-2rem)] max-w-sm pointer-events-none"
        >
            <div className="pointer-events-auto bg-white border border-slate-200 rounded-xl p-3.5 shadow-md">
                <div className="flex items-start justify-between gap-3">
                    <div className="flex items-start gap-2.5 min-w-0">
                        <div className="mt-0.5 text-blue-700 shrink-0">
                            {isBroadcast ? (
                                <Radio className="w-4 h-4" aria-hidden="true" />
                            ) : latest.eventType === 'OnBookingCreated' ||
                            latest.eventType === 'OnWaitlistBookingCreated' ? (
                                <CalendarCheck className="w-4 h-4" aria-hidden="true" />
                            ) : (
                                <Bell className="w-4 h-4" aria-hidden="true" />
                            )}
                        </div>
                        <div className="min-w-0">
                            <p className="text-xs font-medium text-slate-500 tabular-nums">
                                {EVENT_TITLES[latest.eventType]} · {formatTimeHHMM(latest.timestamp)}
                            </p>
                            <p className="mt-0.5 text-sm font-medium text-slate-900 leading-snug">
                                {latest.message}
                            </p>
                            {isBroadcast && onActionSlotReleased && (
                                <button
                                    type="button"
                                    onClick={() => {
                                        onActionSlotReleased(latest.resourceId, latest.from);
                                        onDismiss(latest.id);
                                    }}
                                    className="mt-1.5 text-xs font-semibold text-blue-700 hover:text-blue-800 cursor-pointer"
                                >
                                    Перейти к слоту →
                                </button>
                            )}
                        </div>
                    </div>
                    <button
                        type="button"
                        onClick={() => onDismiss(latest.id)}
                        aria-label="Скрыть уведомление"
                        className="p-1 text-slate-400 hover:text-slate-700 rounded cursor-pointer shrink-0"
                    >
                        <X className="w-4 h-4" />
                    </button>
                </div>
            </div>
        </div>
    );
}