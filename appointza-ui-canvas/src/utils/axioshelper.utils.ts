import axios, { AxiosRequestHeaders } from 'axios';
import { isUnauthorizedApiError } from '@/utils/apiAuth.util';
import { getAuthToken } from '@/utils/authSession.util';
import { trackApiError } from '@/lib/analytics';

function reportApiErrorIfNeeded(url: string, error: unknown) {
  if (axios.isCancel(error)) return;
  const status = (error as { response?: { status?: number } })?.response?.status;
  if (typeof status === 'number' && status >= 400) {
    trackApiError(url, status);
  }
}

function notifySessionExpiredIfNeeded(error: unknown) {
  if (!isUnauthorizedApiError(error)) return;
  // Anonymous visitors have no session to expire; a 401 on a public read must not bounce them to login.
  if (!getAuthToken()) return;
  window.dispatchEvent(
    new CustomEvent<{ returnPath: string }>('appointza:session-expired', {
      detail: { returnPath: window.location.pathname + window.location.search },
    }),
  );
}

export class AxiosHelperUtils {
  constructor() {}

  createAuthorizationHeader(headers: any, skipAuthorization: boolean = false) {
    if (!skipAuthorization) {
      const token = getAuthToken();
      if (token) {
        headers['Authorization'] = `Bearer ${token}`;
      }
    }
    headers['Accept'] = headers?.Accept || 'application/json';
    headers['Content-Type'] = headers['Content-Type'] || 'application/json';
    // Do not set Access-Control-* on outbound requests — those are response headers from the server only.
    return headers;
  }

  async get<T>(
    url: string,
    skipAuthorization: boolean = false,
    headers: Record<string, string> = {},
    config?: { signal?: AbortSignal; timeout?: number },
  ) {
    headers = this.createAuthorizationHeader(headers, skipAuthorization);
    try {
      let response = await axios.get<T>(url, {
        headers: headers,
        signal: config?.signal,
        timeout: config?.timeout,
      });
      return response.data;
    } catch (error) {
      reportApiErrorIfNeeded(url, error);
      notifySessionExpiredIfNeeded(error);
      throw error;
    }
  }

  async delete<T>(
    url: string,
    skipAuthorization: boolean = false,
    headers: Record<string, string> = {},
  ) {
    headers = this.createAuthorizationHeader(headers, skipAuthorization);
    try {
      let response = await axios.delete<T>(url, {
        headers: headers,
      });
      return response.data;
    } catch (error) {
      reportApiErrorIfNeeded(url, error);
      notifySessionExpiredIfNeeded(error);
      throw error;
    }
  }

  async post<T>(
    url: string,
    data: any,
    skipAuthorization: boolean = false,
    headers: Record<string, string> = {},
    config?: { timeout?: number },
  ) {
    // If data is FormData, don't set Content-Type - let axios set it automatically
    const isFormData = data instanceof FormData;
    if (isFormData) {
      headers = this.createAuthorizationHeader({}, skipAuthorization);
      // Remove Content-Type for FormData - axios will set it with boundary
      delete headers['Content-Type'];
    } else {
    headers = this.createAuthorizationHeader(headers, skipAuthorization);
    }
    try {
      let response = await axios.post<T>(url, data, {
        headers,
        timeout: config?.timeout,
      });
      return response.data;
    } catch (error) {
      reportApiErrorIfNeeded(url, error);
      notifySessionExpiredIfNeeded(error);
      throw error;
    }
  }

  async put<T>(
    url: string,
    data: any,
    skipAuthorization: boolean = false,
    headers: Record<string, string> = {},
  ) {
    headers = this.createAuthorizationHeader(headers, skipAuthorization);
    try {
      let response = await axios.put<T>(url, data, {
        headers: headers,
      });
      return response.data;
    } catch (error) {
      reportApiErrorIfNeeded(url, error);
      notifySessionExpiredIfNeeded(error);
      throw error;
    }
  }

  async patch<T>(
    url: string,
    data: any,
    skipAuthorization: boolean = false,
    headers: Record<string, string> = {},
  ) {
    headers = this.createAuthorizationHeader(headers, skipAuthorization);
    try {
      let response = await axios.patch<T>(url, data, {
        headers: headers,
      });
      return response.data;
    } catch (error) {
      reportApiErrorIfNeeded(url, error);
      notifySessionExpiredIfNeeded(error);
      throw error;
    }
  }
}