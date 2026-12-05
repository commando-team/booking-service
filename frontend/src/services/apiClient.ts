import type {
  AuthRequest,
  AuthResponse,
  ConnectionConfig,
  CreateBookingRequest,
  CreateResourceRequest,
  GetBookingResponse,
  GetResourceResponse,
  GetResourcesFilterQuery,
  PagedResult,
  ProblemDetails,
  UpdateResourceRequest,
  UserMeResponse,
} from '../types/api';

export class ApiError extends Error {
  status: number;
  title: string;
  detail: string;

  constructor(status: number, title: string, detail: string) {
    super(detail);
    this.name = 'ApiError';
    this.status = status;
    this.title = title;
    this.detail = detail;
  }
}

function normalizeBaseUrl(url: string): string {
  return url.trim().replace(/\/+$/, '');
}

async function parseErrorResponse(response: Response): Promise<ApiError> {
  let title = response.statusText || 'Ошибка запроса';
  let detail = `Ошибка сервера (${response.status})`;

  try {
    const text = await response.text();
    if (text) {
      const parsed = JSON.parse(text) as ProblemDetails;
      if (parsed.title) title = parsed.title;
      if (parsed.detail) detail = parsed.detail;
    }
  } catch {
    // ignore JSON parse issues
  }

  return new ApiError(response.status, title, detail);
}

async function requestJson<T>(
  baseUrl: string,
  path: string,
  options: RequestInit = {},
  token?: string | null
): Promise<T> {
  const url = `${normalizeBaseUrl(baseUrl)}${path}`;
  const headers = new Headers(options.headers);

  if (options.body && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  let response: Response;
  try {
    response = await fetch(url, {
      ...options,
      headers,
    });
  } catch {
    throw new ApiError(
      0,
      'Ошибка сети',
      'Не удалось связаться с сервером. Проверьте адрес в настройках подключения.'
    );
  }

  if (!response.ok) {
    throw await parseErrorResponse(response);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  const text = await response.text();
  if (!text) {
    return undefined as T;
  }

  try {
    return JSON.parse(text) as T;
  } catch {
    return text as unknown as T;
  }
}

export class BookingApiClient {
  private getConfig: () => ConnectionConfig;
  private getToken: () => string | null;

  constructor(getConfig: () => ConnectionConfig, getToken: () => string | null) {
    this.getConfig = getConfig;
    this.getToken = getToken;
  }

  async authenticate(payload: AuthRequest): Promise<AuthResponse> {
    const cfg = this.getConfig();
    return requestJson<AuthResponse>(cfg.apiBaseUrl, '/api/auth', {
      method: 'POST',
      body: JSON.stringify(payload),
    });
  }

  async getMe(): Promise<UserMeResponse> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<UserMeResponse>(cfg.apiBaseUrl, '/api/auth/me', { method: 'GET' }, token);
  }

  async getResources(filter: GetResourcesFilterQuery = {}): Promise<PagedResult<GetResourceResponse>> {
    const cfg = this.getConfig();
    const token = this.getToken();
    const params = new URLSearchParams();
    if (filter.Search) params.set('Search', filter.Search);
    if (filter.OwnerId) params.set('OwnerId', filter.OwnerId);
    if (filter.Page) params.set('Page', String(filter.Page));
    if (filter.PageSize) params.set('PageSize', String(filter.PageSize));
    const query = params.toString();
    return requestJson<PagedResult<GetResourceResponse>>(
      cfg.apiBaseUrl,
      `/api/resources${query ? `?${query}` : ''}`,
      { method: 'GET' },
      token
    );
  }

  async getResourceById(id: string): Promise<GetResourceResponse> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<GetResourceResponse>(
      cfg.apiBaseUrl,
      `/api/resources/${encodeURIComponent(id)}`,
      { method: 'GET' },
      token
    );
  }

  async createResource(payload: CreateResourceRequest): Promise<string> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<string>(
      cfg.apiBaseUrl,
      '/api/resources',
      {
        method: 'POST',
        body: JSON.stringify(payload),
      },
      token
    );
  }

  async updateResource(id: string, payload: UpdateResourceRequest): Promise<void> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<void>(
      cfg.apiBaseUrl,
      `/api/resources/${encodeURIComponent(id)}`,
      {
        method: 'PUT',
        body: JSON.stringify(payload),
      },
      token
    );
  }

  async deleteResource(id: string): Promise<void> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<void>(
      cfg.apiBaseUrl,
      `/api/resources/${encodeURIComponent(id)}`,
      { method: 'DELETE' },
      token
    );
  }

  async createBooking(payload: CreateBookingRequest): Promise<string> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<string>(
      cfg.apiBaseUrl,
      '/api/bookings',
      {
        method: 'POST',
        body: JSON.stringify(payload),
      },
      token
    );
  }

  async getBookingById(id: string): Promise<GetBookingResponse> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<GetBookingResponse>(
      cfg.apiBaseUrl,
      `/api/bookings/${encodeURIComponent(id)}`,
      { method: 'GET' },
      token
    );
  }

  async confirmBooking(id: string): Promise<void> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<void>(
      cfg.apiBaseUrl,
      `/api/bookings/${encodeURIComponent(id)}`,
      { method: 'POST' },
      token
    );
  }

  async cancelBooking(id: string): Promise<void> {
    const cfg = this.getConfig();
    const token = this.getToken();
    return requestJson<void>(
      cfg.apiBaseUrl,
      `/api/bookings/${encodeURIComponent(id)}`,
      { method: 'DELETE' },
      token
    );
  }
}
