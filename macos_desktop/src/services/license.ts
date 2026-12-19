import { invoke } from '@tauri-apps/api/core';

export const LICENSE_PRODUCT_CODE = 'WMS_DESKTOP';
export const LICENSE_APP_VERSION = '2.0.0';
export const DEFAULT_LICENSE_SERVER_URL = 'https://nhatminh.tech';

const PUBLIC_KEY_MODULUS_B64 =
  'qNRbLb4OsE//8Dd2Cc7UB5QryBZbsdy4pXyiwLobTfZeIB2f/lD6GaZIGxvklafBfse86xJQ6vbquVuMkKZ3PyMb818m0G24W8UuIvCZOLLXcYez/cjI/o7aDMnXYa3RRR7DIXHA425bT9a1BiDWaKIOtbxK7xBpQEcVu4g+ChixUiZXDA9hRfZdqlHRk/LNHFBwbDzF0dOvtzlj2kpKClSJJ9WifRyMzrB2zvHqnwlUB86JTMvGimcrOj80x9aL0DHJfuR6Q2kCjvwnlYblwUOTGtpmapvQo7Z+05GpomyfvcheY8neZb7eS7iUBBG+H3yqKsaFJCoudPGx0goWHw==';

export interface AppLicenseCertificate {
  licenseKey: string;
  customerName: string;
  productCode: string;
  machineId: string;
  expiresAt: string;
  issuedAtUtc: string;
  offlineUntilUtc: string;
  offlineGraceDays: number;
  signature: string;
  serverUrl: string;
  lastVerifiedUtc: string;
  lastSeenUtc: string;
}

interface MachineInfo {
  hardware_uuid: string;
  machine_name: string;
  os_info: string;
  cpu_count: number;
}

interface RawApiResponse {
  ok: boolean;
  status: number;
  body: string;
}

let cachedMachineInfo: MachineInfo | null = null;
let cachedMachineId = '';
let currentCert: AppLicenseCertificate | null = null;
let offlineGraceMode = false;

function b64ToB64Url(b64: string): string {
  return b64.replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/g, '');
}

function utf8ToBase64(s: string): string {
  const bytes = new TextEncoder().encode(s ?? '');
  let bin = '';
  for (let i = 0; i < bytes.length; i++) {
    bin += String.fromCharCode(bytes[i]);
  }
  return btoa(bin);
}

function base64ToBytes(b64: string): Uint8Array {
  const bin = atob(b64.trim());
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) {
    out[i] = bin.charCodeAt(i);
  }
  return out;
}

function normalizeServerUrl(url?: string): string {
  let u = (url || DEFAULT_LICENSE_SERVER_URL).trim().replace(/\/+$/, '');
  if (!u) u = DEFAULT_LICENSE_SERVER_URL;
  if (!/^https?:\/\//i.test(u)) u = `https://${u}`;
  return u;
}

export async function getMachineInfo(): Promise<MachineInfo> {
  if (cachedMachineInfo) return cachedMachineInfo;
  try {
    cachedMachineInfo = await invoke<MachineInfo>('get_machine_info');
  } catch {
    cachedMachineInfo = {
      hardware_uuid: navigator.userAgent || 'MAC-BROWSER',
      machine_name: 'MACBOOK',
      os_info: 'macos',
      cpu_count: navigator.hardwareConcurrency || 4,
    };
  }
  return cachedMachineInfo;
}

export async function getMachineId(): Promise<string> {
  if (cachedMachineId) return cachedMachineId;
  const info = await getMachineInfo();
  const raw = `${info.hardware_uuid.trim().toUpperCase()}|${info.machine_name.trim().toUpperCase()}|${info.cpu_count}`;
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(raw));
  const bytes = new Uint8Array(digest);
  const parts: string[] = [];
  for (let i = 0; i < 8; i += 2) {
    parts.push(
      bytes[i].toString(16).toUpperCase().padStart(2, '0') +
        bytes[i + 1].toString(16).toUpperCase().padStart(2, '0'),
    );
  }
  cachedMachineId = `PC-${parts.join('-')}`;
  return cachedMachineId;
}

function buildCanonicalPayload(cert: AppLicenseCertificate): string {
  return [
    'WMS_APP_LIC_V2',
    utf8ToBase64(cert.licenseKey),
    utf8ToBase64(cert.customerName),
    utf8ToBase64(cert.productCode),
    utf8ToBase64(cert.machineId),
    utf8ToBase64(cert.expiresAt),
    utf8ToBase64(cert.issuedAtUtc),
    utf8ToBase64(cert.offlineUntilUtc),
    String(cert.offlineGraceDays),
  ].join('|');
}

export async function verifyCertificateSignature(cert: AppLicenseCertificate | null): Promise<boolean> {
  if (!cert || !cert.signature) return false;
  try {
    const key = await crypto.subtle.importKey(
      'jwk',
      {
        kty: 'RSA',
        n: b64ToB64Url(PUBLIC_KEY_MODULUS_B64),
        e: 'AQAB',
        alg: 'RS256',
        ext: true,
      },
      { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' },
      false,
      ['verify'],
    );
    const payload = new TextEncoder().encode(buildCanonicalPayload(cert));
    const sig = base64ToBytes(cert.signature);
    return await crypto.subtle.verify(
      'RSASSA-PKCS1-v1_5',
      key,
      sig.buffer as ArrayBuffer,
      payload.buffer as ArrayBuffer,
    );
  } catch {
    return false;
  }
}

async function loadLocalCertificate(): Promise<AppLicenseCertificate | null> {
  try {
    const raw = await invoke<string | null>('read_store_file', { filename: 'app_license' });
    if (raw) {
      const parsed = JSON.parse(raw) as AppLicenseCertificate;
      if (parsed && parsed.licenseKey) {
        currentCert = parsed;
        return parsed;
      }
    }
  } catch {
    const local = localStorage.getItem('wms_macos_license');
    if (local) {
      try {
        const parsed = JSON.parse(local) as AppLicenseCertificate;
        if (parsed && parsed.licenseKey) {
          currentCert = parsed;
          return parsed;
        }
      } catch {
      }
    }
  }
  currentCert = null;
  return null;
}

async function saveLocalCertificate(cert: AppLicenseCertificate | null): Promise<void> {
  currentCert = cert;
  const content = cert ? JSON.stringify(cert) : '';
  if (cert) localStorage.setItem('wms_macos_license', content);
  else localStorage.removeItem('wms_macos_license');
  try {
    await invoke('write_store_file', { filename: 'app_license', content });
  } catch {
  }
}

async function postLicenseJson(
  serverUrl: string,
  endpoint: string,
  payload: Record<string, unknown>,
): Promise<{ ok: boolean; data?: Record<string, unknown>; error?: string }> {
  const baseUrl = normalizeServerUrl(serverUrl);
  const body = JSON.stringify(payload);
  try {
    let res: RawApiResponse;
    try {
      res = await invoke<RawApiResponse>('api_request', {
        method: 'POST',
        baseUrl,
        endpoint,
        body,
      });
    } catch {
      const r = await fetch(`${baseUrl}${endpoint}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body,
      });
      res = { ok: r.ok, status: r.status, body: await r.text() };
    }
    if (!res.body) return { ok: false, error: `HTTP ${res.status}` };
    const parsed = JSON.parse(res.body) as Record<string, unknown>;
    return { ok: true, data: parsed };
  } catch (err) {
    return {
      ok: false,
      error: `Không thể kết nối máy chủ bản quyền: ${err instanceof Error ? err.message : String(err)}`,
    };
  }
}

function parseCertificate(resp: Record<string, unknown>, serverUrl: string): AppLicenseCertificate | null {
  const c = resp.certificate as Record<string, unknown> | undefined;
  if (!c || typeof c !== 'object') return null;
  const nowUtc = new Date().toISOString().replace(/\.\d+Z$/, 'Z');
  return {
    licenseKey: String(c.licenseKey ?? '').trim().toUpperCase(),
    customerName: String(c.customerName ?? ''),
    productCode: String(c.productCode ?? ''),
    machineId: String(c.machineId ?? '').trim().toUpperCase(),
    expiresAt: String(c.expiresAt ?? ''),
    issuedAtUtc: String(c.issuedAtUtc ?? ''),
    offlineUntilUtc: String(c.offlineUntilUtc ?? ''),
    offlineGraceDays: Number(c.offlineGraceDays ?? 7) || 7,
    signature: String(c.signature ?? ''),
    serverUrl,
    lastVerifiedUtc: nowUtc,
    lastSeenUtc: nowUtc,
  };
}

export function getCurrentCertificate(): AppLicenseCertificate | null {
  return currentCert;
}

export function isOfflineGraceMode(): boolean {
  return offlineGraceMode;
}

export function getMaskedLicenseKey(cert = currentCert): string {
  if (!cert?.licenseKey) return '-';
  const k = cert.licenseKey.trim();
  if (k.length <= 8) return k;
  return `${k.slice(0, 4)}-****-****-${k.slice(-4)}`;
}

export async function activateOnline(
  licenseKey: string,
  serverUrl = DEFAULT_LICENSE_SERVER_URL,
): Promise<{ ok: boolean; message: string }> {
  const normKey = licenseKey.trim().toUpperCase();
  if (!normKey) return { ok: false, message: 'Vui lòng nhập License Key.' };
  const normUrl = normalizeServerUrl(serverUrl);
  const info = await getMachineInfo();
  const machineId = await getMachineId();

  const res = await postLicenseJson(normUrl, '/api/v1/license/activate', {
    licenseKey: normKey,
    machineId,
    machineName: info.machine_name,
    osInfo: info.os_info,
    appVersion: LICENSE_APP_VERSION,
    productCode: LICENSE_PRODUCT_CODE,
  });
  if (!res.ok || !res.data) return { ok: false, message: res.error || 'Lỗi kết nối máy chủ bản quyền.' };

  if (!res.data.valid) {
    return {
      ok: false,
      message: String(res.data.message || res.data.detail || 'Kích hoạt bản quyền thất bại.'),
    };
  }

  const cert = parseCertificate(res.data, normUrl);
  if (
    !cert ||
    cert.machineId.toUpperCase() !== machineId.toUpperCase() ||
    cert.productCode.toUpperCase() !== LICENSE_PRODUCT_CODE ||
    !(await verifyCertificateSignature(cert))
  ) {
    return { ok: false, message: 'Chứng chỉ bản quyền từ máy chủ không hợp lệ hoặc sai chữ ký số.' };
  }

  await saveLocalCertificate(cert);
  offlineGraceMode = false;
  return { ok: true, message: 'Kích hoạt bản quyền thành công.' };
}

export async function activateByMachineOnline(
  serverUrl = DEFAULT_LICENSE_SERVER_URL,
): Promise<{ ok: boolean; message: string }> {
  const normUrl = normalizeServerUrl(serverUrl);
  const info = await getMachineInfo();
  const machineId = await getMachineId();

  const res = await postLicenseJson(normUrl, '/api/v1/license/activate-by-machine', {
    machineId,
    machineName: info.machine_name,
    osInfo: info.os_info,
    appVersion: LICENSE_APP_VERSION,
    productCode: LICENSE_PRODUCT_CODE,
  });
  if (!res.ok || !res.data) return { ok: false, message: res.error || 'Lỗi kết nối máy chủ bản quyền.' };

  if (!res.data.valid) {
    return {
      ok: false,
      message: String(res.data.message || res.data.detail || 'Mã thiết bị chưa được cấp bản quyền.'),
    };
  }

  const cert = parseCertificate(res.data, normUrl);
  if (
    !cert ||
    cert.machineId.toUpperCase() !== machineId.toUpperCase() ||
    cert.productCode.toUpperCase() !== LICENSE_PRODUCT_CODE ||
    !(await verifyCertificateSignature(cert))
  ) {
    return { ok: false, message: 'Chứng chỉ bản quyền từ máy chủ không hợp lệ hoặc sai chữ ký số.' };
  }

  await saveLocalCertificate(cert);
  offlineGraceMode = false;
  return { ok: true, message: 'Kích hoạt bản quyền thành công.' };
}

export async function waitForMachineActivationOnline(
  timeoutMs = 10000,
  serverUrl = DEFAULT_LICENSE_SERVER_URL,
): Promise<{ ok: boolean; pending: boolean; message: string }> {
  const normUrl = normalizeServerUrl(serverUrl);
  const info = await getMachineInfo();
  const machineId = await getMachineId();

  const res = await postLicenseJson(normUrl, '/api/v1/license/wait-activation', {
    machineId,
    machineName: info.machine_name,
    osInfo: info.os_info,
    appVersion: LICENSE_APP_VERSION,
    productCode: LICENSE_PRODUCT_CODE,
    timeoutMs,
  });
  if (!res.ok || !res.data) {
    return { ok: false, pending: false, message: res.error || 'Lỗi kết nối máy chủ bản quyền.' };
  }
  if (!res.data.valid) {
    return {
      ok: false,
      pending: Boolean(res.data.pending),
      message: String(res.data.message || res.data.detail || 'Đang chờ cấp quyền...'),
    };
  }
  const cert = parseCertificate(res.data, normUrl);
  if (
    !cert ||
    cert.machineId.toUpperCase() !== machineId.toUpperCase() ||
    cert.productCode.toUpperCase() !== LICENSE_PRODUCT_CODE ||
    !(await verifyCertificateSignature(cert))
  ) {
    return { ok: false, pending: false, message: 'Chứng chỉ bản quyền từ máy chủ không hợp lệ.' };
  }
  await saveLocalCertificate(cert);
  offlineGraceMode = false;
  return { ok: true, pending: false, message: 'Kích hoạt bản quyền thành công.' };
}

export async function reverifyOnline(): Promise<{ ok: boolean; revoked: boolean; message: string }> {
  const cert = currentCert || (await loadLocalCertificate());
  if (!cert) return { ok: false, revoked: false, message: 'Ứng dụng chưa được kích hoạt bản quyền.' };
  const normUrl = normalizeServerUrl(cert.serverUrl);
  const machineId = await getMachineId();

  const res = await postLicenseJson(normUrl, '/api/v1/license/verify', {
    licenseKey: cert.licenseKey,
    machineId,
    appVersion: LICENSE_APP_VERSION,
    productCode: LICENSE_PRODUCT_CODE,
  });
  if (!res.ok || !res.data) {
    return { ok: false, revoked: false, message: res.error || 'Không thể kết nối máy chủ bản quyền.' };
  }
  if (!res.data.valid) {
    await saveLocalCertificate(null);
    offlineGraceMode = false;
    return {
      ok: false,
      revoked: true,
      message: String(res.data.message || res.data.detail || 'Bản quyền đã bị thu hồi hoặc hết hạn.'),
    };
  }
  const refreshed = parseCertificate(res.data, normUrl);
  if (
    !refreshed ||
    refreshed.machineId.toUpperCase() !== machineId.toUpperCase() ||
    !(await verifyCertificateSignature(refreshed))
  ) {
    return { ok: false, revoked: false, message: 'Chữ ký xác thực từ máy chủ không hợp lệ.' };
  }
  await saveLocalCertificate(refreshed);
  offlineGraceMode = false;
  return { ok: true, revoked: false, message: 'Đã xác thực bản quyền trực tuyến thành công.' };
}

export async function validateLicenseOnStartup(): Promise<{ ok: boolean; reason: string }> {
  const cert = await loadLocalCertificate();
  if (!cert) {
    const auto = await activateByMachineOnline(DEFAULT_LICENSE_SERVER_URL);
    if (auto.ok) return { ok: true, reason: '' };
    return { ok: false, reason: 'Ứng dụng chưa được kích hoạt bản quyền.' };
  }

  const machineId = await getMachineId();
  if (
    cert.productCode.toUpperCase() !== LICENSE_PRODUCT_CODE ||
    cert.machineId.toUpperCase() !== machineId.toUpperCase() ||
    !(await verifyCertificateSignature(cert))
  ) {
    await saveLocalCertificate(null);
    return { ok: false, reason: 'Dữ liệu bản quyền trên máy không hợp lệ hoặc không khớp thiết bị.' };
  }

  const verified = await reverifyOnline();
  if (verified.ok) return { ok: true, reason: '' };
  if (verified.revoked) return { ok: false, reason: verified.message };

  const now = Date.now();
  const lastSeen = Date.parse(cert.lastSeenUtc);
  if (!Number.isNaN(lastSeen) && now < lastSeen - 2 * 3600 * 1000) {
    return {
      ok: false,
      reason: 'Đồng hồ hệ thống bị chỉnh lùi. Vui lòng đồng bộ giờ và kết nối Internet để xác thực bản quyền.',
    };
  }

  const expTime = Date.parse(`${cert.expiresAt}T23:59:59Z`);
  if (Number.isNaN(expTime) || now > expTime) {
    return { ok: false, reason: `Bản quyền ứng dụng đã hết hạn (${cert.expiresAt}).` };
  }

  const offlineUntil = Date.parse(cert.offlineUntilUtc);
  if (Number.isNaN(offlineUntil) || now > offlineUntil) {
    return {
      ok: false,
      reason: `Đã hết thời gian chạy offline (${cert.offlineGraceDays} ngày). Vui lòng kết nối Internet để xác thực lại bản quyền.`,
    };
  }

  const updated: AppLicenseCertificate = {
    ...cert,
    lastSeenUtc: new Date().toISOString().replace(/\.\d+Z$/, 'Z'),
  };
  await saveLocalCertificate(updated);
  offlineGraceMode = true;
  return { ok: true, reason: '' };
}

export async function deactivateOnline(): Promise<{ ok: boolean; message: string }> {
  const cert = currentCert || (await loadLocalCertificate());
  if (!cert) {
    await saveLocalCertificate(null);
    return { ok: true, message: 'Đã xóa bản quyền cục bộ.' };
  }
  const normUrl = normalizeServerUrl(cert.serverUrl);
  const machineId = await getMachineId();
  const res = await postLicenseJson(normUrl, '/api/v1/license/deactivate', {
    licenseKey: cert.licenseKey,
    machineId,
  });
  await saveLocalCertificate(null);
  offlineGraceMode = false;
  if (!res.ok) {
    return {
      ok: true,
      message: 'Đã xóa bản quyền trên máy này (không kết nối được server để giải phóng slot tự động).',
    };
  }
  return { ok: true, message: 'Đã hủy kích hoạt bản quyền trên máy này và giải phóng slot.' };
}
