import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AuthScreen } from './components/AuthScreen';
import { ConfirmDialog } from './components/ConfirmDialog';
import { ConnectionSettingsView } from './components/ConnectionSettingsView';
import { NotificationsView } from './components/NotificationsView';
import { PersonalCabinetView } from './components/PersonalCabinetView';
import { ResourceModal } from './components/ResourceModal';
import { ResourcesSidebar } from './components/ResourcesSidebar';
import { SlotBookingPanel } from './components/SlotBookingPanel';
import { ToastStack } from './components/ToastStack';
import { TopBar, type AppView } from './components/TopBar';
import { ApiError, BookingApiClient } from './services/apiClient';
import { NotificationSignalRClient } from './services/signalrClient';
import {
    type BookingNotificationMessage,
    type ConnectionConfig,
    type GetResourceResponse,
    type NotificationEntry,
    type NotificationEventType,
    type PagedResult,
    type SignalRConnectionState,
    type SlotReleasedMessage,
    type UserMeResponse,
} from './types/api';
import { normalizeBookingStatus, toLocalDateKey } from './utils/bookingLogic';

const TOKEN_KEY = 'slotflow_auth_token_v1';
const CONFIG_KEY = 'slotflow_connection_config_v1';

const DEFAULT_CONFIG: ConnectionConfig = {
    apiBaseUrl: 'http://localhost:8080',
    notificationBaseUrl: 'http://localhost:8081/notification',
};

function loadInitialConfig(): ConnectionConfig {
    try {
        const raw = window.localStorage.getItem(CONFIG_KEY);
        if (!raw) return DEFAULT_CONFIG;
        const parsed = JSON.parse(raw) as Partial<ConnectionConfig>;
        return {
            apiBaseUrl: parsed.apiBaseUrl || DEFAULT_CONFIG.apiBaseUrl,
            notificationBaseUrl: parsed.notificationBaseUrl || DEFAULT_CONFIG.notificationBaseUrl,
        };
    } catch {
        return DEFAULT_CONFIG;
    }
}

export default function App() {
    const [config, setConfig] = useState<ConnectionConfig>(loadInitialConfig);
    const [token, setToken] = useState<string | null>(() => {
        try {
            return window.localStorage.getItem(TOKEN_KEY);
        } catch {
            return null;
        }
    });

    const configRef = useRef(config);
    configRef.current = config;
    const tokenRef = useRef(token);
    tokenRef.current = token;

    const apiClient = useMemo(
        () => new BookingApiClient(() => configRef.current, () => tokenRef.current),
        []
    );

    // Navigation & Auth State
    const [activeView, setActiveView] = useState<AppView>('booking');
    const activeViewRef = useRef<AppView>(activeView);
    activeViewRef.current = activeView;
    const [authLoading, setAuthLoading] = useState(false);
    const [authError, setAuthError] = useState<string | null>(null);
    const [me, setMe] = useState<UserMeResponse | null>(null);
    const [meLoading, setMeLoading] = useState(false);
    const [meError, setMeError] = useState<string | null>(null);

    // Resources State
    const [pagedResources, setPagedResources] = useState<PagedResult<GetResourceResponse> | null>(null);
    const [resourcesLoading, setResourcesLoading] = useState(false);
    const [resourcesError, setResourcesError] = useState<string | null>(null);
    const [search, setSearch] = useState('');
    const [onlyMine, setOnlyMine] = useState(false);
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(10);
    const [selectedResourceId, setSelectedResourceId] = useState<string | null>(null);
    const [selectedResourceDetail, setSelectedResourceDetail] = useState<GetResourceResponse | null>(null);
    const [detailLoading, setDetailLoading] = useState(false);
    const [selectedDateKey, setSelectedDateKey] = useState(() => toLocalDateKey(new Date()));

    // Modals State
    const [resourceModal, setResourceModal] = useState<{
        open: boolean;
        mode: 'create' | 'edit';
        resource?: GetResourceResponse;
    }>({ open: false, mode: 'create' });
    const [resourceModalSubmitting, setResourceModalSubmitting] = useState(false);
    const [resourceModalError, setResourceModalError] = useState<string | null>(null);

    const [deleteTarget, setDeleteTarget] = useState<GetResourceResponse | null>(null);
    const [deleteBusy, setDeleteBusy] = useState(false);

    // Notifications State
    const [signalRState, setSignalRState] = useState<SignalRConnectionState>('disconnected');
    const [signalRError, setSignalRError] = useState<string | null>(null);
    const [subscribedResourceIds, setSubscribedResourceIds] = useState<string[]>([]);
    const [notifications, setNotifications] = useState<NotificationEntry[]>([]);
    const [toasts, setToasts] = useState<NotificationEntry[]>([]);

    const handleUpdateConfig = useCallback((next: ConnectionConfig) => {
        setConfig(next);
        configRef.current = next;
        try {
            window.localStorage.setItem(CONFIG_KEY, JSON.stringify(next));
        } catch {
            // ignore
        }
    }, []);

    const handleLogout = useCallback(() => {
        setToken(null);
        tokenRef.current = null;
        setMe(null);
        setPagedResources(null);
        setSelectedResourceId(null);
        setSelectedResourceDetail(null);
        setSubscribedResourceIds([]);
        try {
            window.localStorage.removeItem(TOKEN_KEY);
        } catch {
            // ignore
        }
    }, []);

    const fetchMe = useCallback(async () => {
        if (!tokenRef.current) return;
        setMeLoading(true);
        setMeError(null);
        try {
            const data = await apiClient.getMe();
            setMe(data);
        } catch (err) {
            if (err instanceof ApiError && err.status === 401) {
                handleLogout();
                setAuthError('Сессия истекла. Войдите снова.');
                return;
            }
            setMeError(err instanceof Error ? err.message : 'Ошибка загрузки профиля.');
        } finally {
            setMeLoading(false);
        }
    }, [apiClient, handleLogout]);

    const fetchResources = useCallback(async () => {
        if (!tokenRef.current) return;
        setResourcesLoading(true);
        setResourcesError(null);
        try {
            const result = await apiClient.getResources({
                Search: search.trim() || undefined,
                OwnerId: onlyMine && me?.id ? me.id : undefined,
                Page: page,
                PageSize: pageSize,
            });
            setPagedResources(result);
            if (result.items.length > 0) {
                setSelectedResourceId((prev) => {
                    if (prev && result.items.some((r) => r.id === prev)) return prev;
                    return result.items[0].id;
                });
            }
        } catch (err) {
            if (err instanceof ApiError && err.status === 401) {
                handleLogout();
                return;
            }
            setResourcesError(err instanceof Error ? err.message : 'Ошибка загрузки ресурсов.');
        } finally {
            setResourcesLoading(false);
        }
    }, [apiClient, handleLogout, me?.id, onlyMine, page, pageSize, search]);

    const fetchResourceDetail = useCallback(
        async (id: string) => {
            if (!tokenRef.current) return;
            setDetailLoading(true);
            try {
                const res = await apiClient.getResourceById(id);
                setSelectedResourceDetail(res);
            } catch {
                // Fallback to list item if transient
            } finally {
                setDetailLoading(false);
            }
        },
        [apiClient]
    );

    const pushNotification = useCallback(
        (
            eventType: NotificationEventType,
            payload: BookingNotificationMessage | SlotReleasedMessage
        ) => {
            const isReleased = eventType === 'OnSlotReleased';
            const rel = payload as SlotReleasedMessage;
            const bmsg = payload as BookingNotificationMessage;

            const entry: NotificationEntry = {
                id: `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
                eventType,
                bookingId: payload.bookingId,
                resourceId: payload.resourceId,
                userId: isReleased ? undefined : bmsg.userId,
                status: isReleased ? undefined : normalizeBookingStatus(bmsg.status),
                from: isReleased ? rel.from : undefined,
                to: isReleased ? rel.to : undefined,
                message: payload.message,
                timestamp: isReleased ? rel.releasedAt : bmsg.timestamp,
                correlationId: payload.correlationId,
                traceId: payload.traceId,
                read: false,
            };

            setNotifications((prev) => [entry, ...prev].slice(0, 100));
            if (activeViewRef.current !== 'notifications') {
                setToasts((prev) => [entry, ...prev].slice(0, 2));
                setTimeout(() => {
                    setToasts((prev) => prev.filter((t) => t.id !== entry.id));
                }, 4500);
            }

            void fetchMe();
            void fetchResources();
            if (selectedResourceId && payload.resourceId === selectedResourceId) {
                void fetchResourceDetail(selectedResourceId);
            }
        },
        [fetchMe, fetchResourceDetail, fetchResources, selectedResourceId]
    );

    const pushNotificationRef = useRef(pushNotification);
    pushNotificationRef.current = pushNotification;

    const signalRRef = useRef<NotificationSignalRClient | null>(null);
    if (!signalRRef.current) {
        signalRRef.current = new NotificationSignalRClient({
            onStateChange: (st, errMsg) => {
                setSignalRState(st);
                setSignalRError(errMsg ?? null);
            },
            onBookingCreated: (msg) => pushNotificationRef.current('OnBookingCreated', msg),
            onBookingStatusChanged: (msg) => pushNotificationRef.current('OnBookingStatusChanged', msg),
            onBookingCancelled: (msg) => pushNotificationRef.current('OnBookingCancelled', msg),
            onSlotReleased: (msg) => pushNotificationRef.current('OnSlotReleased', msg),
            onWaitlistBookingCreated: (msg) => pushNotificationRef.current('OnWaitlistBookingCreated', msg),
        });
    }

    const connectSignalR = useCallback(async () => {
        const client = signalRRef.current;
        const currentToken = tokenRef.current;
        if (!client || !currentToken) return;
        try {
            await client.connect(configRef.current, currentToken);
            for (const rid of subscribedResourceIds) {
                await client.subscribeToResource(rid);
            }
        } catch {
            setSignalRError('Не удалось подключиться к службе уведомлений.');
        }
    }, [subscribedResourceIds]);

    const handleAuthenticate = useCallback(
        async (username: string, password: string) => {
            setAuthLoading(true);
            setAuthError(null);
            try {
                const res = await apiClient.authenticate({ username, password });
                if (!res.token) {
                    throw new Error('Сервер не подтвердил авторизацию.');
                }
                setToken(res.token);
                tokenRef.current = res.token;
                try {
                    window.localStorage.setItem(TOKEN_KEY, res.token);
                } catch {
                    // ignore
                }
            } catch (err) {
                setAuthError(err instanceof Error ? err.message : 'Ошибка авторизации.');
            } finally {
                setAuthLoading(false);
            }
        },
        [apiClient]
    );

    useEffect(() => {
        window.scrollTo({ top: 0, behavior: 'instant' as ScrollBehavior });
    }, [activeView]);

    useEffect(() => {
        if (!token) {
            void signalRRef.current?.disconnect();
            return;
        }
        void fetchMe();
    }, [token, config.apiBaseUrl, fetchMe]);

    useEffect(() => {
        if (!token) return;
        void fetchResources();
    }, [token, config.apiBaseUrl, fetchResources]);

    useEffect(() => {
        if (!token || !me?.id) return;
        void connectSignalR();
        return () => {
            void signalRRef.current?.disconnect();
        };
    }, [token, me?.id, config.notificationBaseUrl]);

    useEffect(() => {
        if (token && selectedResourceId) {
            void fetchResourceDetail(selectedResourceId);
        } else {
            setSelectedResourceDetail(null);
        }
    }, [token, selectedResourceId, fetchResourceDetail]);

    const resourcesById = useMemo(() => {
        const map: Record<string, GetResourceResponse> = {};
        for (const r of pagedResources?.items ?? []) {
            map[r.id] = r;
        }
        if (selectedResourceDetail) {
            map[selectedResourceDetail.id] = selectedResourceDetail;
        }
        return map;
    }, [pagedResources?.items, selectedResourceDetail]);

    const activeResource = useMemo(() => {
        if (!selectedResourceId) return null;
        return selectedResourceDetail?.id === selectedResourceId
            ? selectedResourceDetail
            : resourcesById[selectedResourceId] ?? null;
    }, [resourcesById, selectedResourceDetail, selectedResourceId]);

    const unreadCount = useMemo(
        () => notifications.filter((n) => !n.read).length,
        [notifications]
    );

    const handleSaveResourceModal = async (name: string) => {
        setResourceModalSubmitting(true);
        setResourceModalError(null);
        try {
            if (resourceModal.mode === 'create') {
                const createdId = await apiClient.createResource({ name });
                setResourceModal({ open: false, mode: 'create' });
                await fetchResources();
                setSelectedResourceId(createdId);
                setActiveView('booking');
            } else if (resourceModal.resource) {
                await apiClient.updateResource(resourceModal.resource.id, { name });
                setResourceModal({ open: false, mode: 'create' });
                await fetchResources();
                if (selectedResourceId === resourceModal.resource.id) {
                    await fetchResourceDetail(resourceModal.resource.id);
                }
            }
        } catch (err) {
            setResourceModalError(err instanceof Error ? err.message : 'Ошибка сохранения ресурса.');
        } finally {
            setResourceModalSubmitting(false);
        }
    };

    const handleConfirmDeleteResource = async () => {
        if (!deleteTarget) return;
        setDeleteBusy(true);
        try {
            await apiClient.deleteResource(deleteTarget.id);
            if (selectedResourceId === deleteTarget.id) {
                setSelectedResourceId(null);
                setSelectedResourceDetail(null);
            }
            setDeleteTarget(null);
            await fetchResources();
        } catch (err) {
            setResourcesError(err instanceof Error ? err.message : 'Ошибка удаления ресурса.');
            setDeleteTarget(null);
        } finally {
            setDeleteBusy(false);
        }
    };

    const handleToggleSubscription = async (resourceId: string) => {
        const isSub = subscribedResourceIds.includes(resourceId);
        if (isSub) {
            await signalRRef.current?.unsubscribeFromResource(resourceId);
            setSubscribedResourceIds((prev) => prev.filter((id) => id !== resourceId));
        } else {
            await signalRRef.current?.subscribeToResource(resourceId);
            setSubscribedResourceIds((prev) => [...prev, resourceId]);
        }
    };

    const handleCreateBooking = async (resourceId: string, fromIso: string, toIso: string) => {
        const id = await apiClient.createBooking({ resourceId, from: fromIso, to: toIso });
        await Promise.all([fetchResources(), fetchResourceDetail(resourceId), fetchMe()]);
        return id;
    };

    const handleConfirmBooking = async (bookingId: string) => {
        await apiClient.confirmBooking(bookingId);
        await Promise.all([
            fetchMe(),
            fetchResources(),
            selectedResourceId ? fetchResourceDetail(selectedResourceId) : Promise.resolve(),
        ]);
    };

    const handleCancelBooking = async (bookingId: string) => {
        await apiClient.cancelBooking(bookingId);
        await Promise.all([
            fetchMe(),
            fetchResources(),
            selectedResourceId ? fetchResourceDetail(selectedResourceId) : Promise.resolve(),
        ]);
    };

    const handleNavigateToResource = (resourceId: string, dateIso?: string) => {
        setSelectedResourceId(resourceId);
        if (dateIso) {
            setSelectedDateKey(toLocalDateKey(new Date(dateIso)));
        }
        setActiveView('booking');
    };

    if (!token) {
        return (
            <AuthScreen
                config={config}
                onUpdateConfig={handleUpdateConfig}
                onSubmitAuth={handleAuthenticate}
                loading={authLoading}
                error={authError}
            />
        );
    }

    return (
        <div className="min-h-screen bg-slate-50 flex flex-col">
            <TopBar
                activeView={activeView}
                onNavigate={(view) => {
                    setActiveView(view);
                    if (view === 'notifications') {
                        setNotifications((prev) => prev.map((n) => ({ ...n, read: true })));
                    }
                }}
                onCreateResource={() => {
                    setResourceModalError(null);
                    setResourceModal({ open: true, mode: 'create' });
                }}
                unreadCount={unreadCount}
            />

            <main className="flex-1 max-w-[1440px] w-full mx-auto px-4 sm:px-6 lg:px-8 py-6 sm:py-8">
                {activeView === 'booking' && (
                    <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
                        <div className="lg:col-span-4">
                            <ResourcesSidebar
                                pagedResources={pagedResources}
                                loading={resourcesLoading}
                                error={resourcesError}
                                search={search}
                                onlyMine={onlyMine}
                                page={page}
                                pageSize={pageSize}
                                selectedResourceId={selectedResourceId}
                                currentUserId={me?.id ?? ''}
                                subscribedResourceIds={subscribedResourceIds}
                                onSearchChange={(val) => {
                                    setSearch(val);
                                    setPage(1);
                                }}
                                onOnlyMineChange={(val) => {
                                    setOnlyMine(val);
                                    setPage(1);
                                }}
                                onPageChange={setPage}
                                onPageSizeChange={(size) => {
                                    setPageSize(size);
                                    setPage(1);
                                }}
                                onSelectResource={(id) => setSelectedResourceId(id)}
                                onEditResource={(res) => {
                                    setResourceModalError(null);
                                    setResourceModal({ open: true, mode: 'edit', resource: res });
                                }}
                                onDeleteResource={(res) => setDeleteTarget(res)}
                                onToggleSubscription={(rid) => void handleToggleSubscription(rid)}
                                onRetry={() => void fetchResources()}
                            />
                        </div>

                        <div className="lg:col-span-8">
                            <SlotBookingPanel
                                resource={activeResource}
                                loadingResource={detailLoading}
                                isSubscribed={
                                    activeResource ? subscribedResourceIds.includes(activeResource.id) : false
                                }
                                selectedDateKey={selectedDateKey}
                                onSelectDateKey={setSelectedDateKey}
                                onToggleSubscription={(rid) => void handleToggleSubscription(rid)}
                                onRefreshResource={(rid) => void fetchResourceDetail(rid)}
                                onCreateBooking={handleCreateBooking}
                                onInspectBooking={(bid) => apiClient.getBookingById(bid)}
                                onOpenCabinet={() => setActiveView('cabinet')}
                            />
                        </div>
                    </div>
                )}

                {activeView === 'cabinet' && (
                    <PersonalCabinetView
                        me={me}
                        loading={meLoading}
                        error={meError}
                        resourcesById={resourcesById}
                        onRefresh={fetchMe}
                        onConfirmBooking={handleConfirmBooking}
                        onCancelBooking={handleCancelBooking}
                        onLookupBooking={(bid) => apiClient.getBookingById(bid)}
                        onNavigateToResource={handleNavigateToResource}
                        onLogout={handleLogout}
                    />
                )}

                {activeView === 'notifications' && (
                    <NotificationsView
                        connectionState={signalRState}
                        connectionError={signalRError}
                        currentUserId={me?.id ?? ''}
                        notifications={notifications}
                        resources={pagedResources?.items ?? []}
                        subscribedResourceIds={subscribedResourceIds}
                        onReconnect={connectSignalR}
                        onSubscribeToResource={async (rid) => {
                            await signalRRef.current?.subscribeToResource(rid);
                            setSubscribedResourceIds((prev) => (prev.includes(rid) ? prev : [...prev, rid]));
                        }}
                        onUnsubscribeFromResource={async (rid) => {
                            await signalRRef.current?.unsubscribeFromResource(rid);
                            setSubscribedResourceIds((prev) => prev.filter((id) => id !== rid));
                        }}
                        onSubscribeToUser={async (uid) => {
                            await signalRRef.current?.subscribeToUser(uid);
                        }}
                        onMarkAllRead={() =>
                            setNotifications((prev) => prev.map((n) => ({ ...n, read: true })))
                        }
                        onClearAll={() => setNotifications([])}
                        onBookReleasedSlot={handleNavigateToResource}
                    />
                )}

                {activeView === 'connection' && (
                    <ConnectionSettingsView
                        config={config}
                        signalRState={signalRState}
                        onSaveConfig={async (next) => {
                            handleUpdateConfig(next);
                            await Promise.all([fetchMe(), fetchResources(), connectSignalR()]);
                        }}
                    />
                )}
            </main>

            <ResourceModal
                open={resourceModal.open}
                mode={resourceModal.mode}
                initialName={resourceModal.resource?.name ?? ''}
                submitting={resourceModalSubmitting}
                error={resourceModalError}
                onClose={() => setResourceModal({ open: false, mode: 'create' })}
                onSubmit={handleSaveResourceModal}
            />

            <ConfirmDialog
                open={Boolean(deleteTarget)}
                title="Удалить ресурс?"
                description={
                    deleteTarget
                        ? `Ресурс «${deleteTarget.name}» будет удалён без возможности восстановления.`
                        : ''
                }
                busy={deleteBusy}
                onCancel={() => setDeleteTarget(null)}
                onConfirm={() => void handleConfirmDeleteResource()}
            />

            <ToastStack
                toasts={toasts}
                onDismiss={(id) => setToasts((prev) => prev.filter((t) => t.id !== id))}
                onActionSlotReleased={handleNavigateToResource}
            />
        </div>
    );
}