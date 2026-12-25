import { invoke } from '@tauri-apps/api/core';

export const LICENSE_PRODUCT_CODE = 'WMS_DESKTOP';
export const LICENSE_APP_VERSION = '2.0.0';
export const DEFAULT_LICENSE_SERVER_URL = 'https://nhatminh.tech';

const TRUSTED_LICENSE_HOST = 'nhatminh.tech';
const EXPECTED_KEY_FP_HEX = '117D6978BE090AEBD695F149664EA778B846C30373A0C7A50F2FE088539FF9CE';
const OBFUSCATED_MODULUS_CHUNKS = [
  '557E38F52F40B7B34A92ECE640C82BB3F9F15B5E5A4F6BD480EEE9C043AD22D2C36A1E674F3EDD85F34AE0AB8DB33895733D0F8333CEBDFA2F0B30AC09F078FB',
  '9E71D0C777DEAA042EE7B572F95F87C6FAEBD4BB3C76BFD26B8807096E1782351814009900EE04324E8D6DC52FC6897C6FB4C694ABB107A5C5353E5BD128C59C',
  'CC78C50F1DC1E639C3BFF14118158DF9F10A63A4BDBBE63F0AA5F2E3A37CA5AE4943A4AD9393BB901B320DFE184C80DDD97DFD61EDD511062219D19F2D1159CF',
  'EDDB6A6635F40455F72CE7F71CC0DA35EE89C95227546C7CC664F593A85F0D0842378B669267B9B92B9C70483D62CE2A52465982A75BB3662B865AD10B9C591B',
];
const ENVELOPE_PREFIX = 'WML3:';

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

function bytesToBase64(bytes: Uint8Array): string {
  let bin = '';
  for (let i = 0; i < bytes.length; i++) {
    bin += String.fromCharCode(bytes[i]);
  }
  return btoa(bin);
}

function bytesToHex(bytes: Uint8Array): string {
  let out = '';
  for (let i = 0; i < bytes.length; i++) {
    out += bytes[i].toString(16).toUpperCase().padStart(2, '0');
  }
  return out;
}

function hexToBytes(hex: string): Uint8Array | null {
  if (!hex || hex.length % 2 !== 0) return null;
  const out = new Uint8Array(hex.length / 2);
  for (let i = 0; i < out.length; i++) {
    const v = parseInt(hex.slice(i * 2, i * 2 + 2), 16);
    if (Number.isNaN(v)) return null;
    out[i] = v;
  }
  return out;
}

function utf8ToBase64(s: string): string {
  return bytesToBase64(new TextEncoder().encode(s ?? ''));
}

function base64ToBytes(b64: string): Uint8Array {
  const bin = atob(b64.trim());
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) {
    out[i] = bin.charCodeAt(i);
  }
  return out;
}

async function resolvePublicKeyModulusB64Url(): Promise<string | null> {
  const enc = hexToBytes(OBFUSCATED_MODULUS_CHUNKS.join(''));
  if (!enc || enc.length !== 256) return null;
  const mod = new Uint8Array(enc.length);
  for (let i = 0; i < enc.length; i++) {
    const mask = ((i * 73 + 0xa7) ^ 0x5a) & 0xff;
    mod[i] = enc[i] ^ mask;
  }
  const fpBuf = await crypto.subtle.digest('SHA-256', mod);
  const fpHex = bytesToHex(new Uint8Array(fpBuf));
  if (fpHex !== EXPECTED_KEY_FP_HEX) return null;
  return b64ToB64Url(bytesToBase64(mod));
}

function normalizeServerUrl(url?: string): string {
  let u = (url || DEFAULT_LICENSE_SERVER_URL).trim().replace(/\/+$/, '');
  if (!u) u = DEFAULT_LICENSE_SERVER_URL;
  if (!/^https?:\/\//i.test(u)) u = `https://${u}`;
  try {
    const parsed = new URL(u);
    const host = parsed.hostname.toLowerCase();
    const trusted = host === TRUSTED_LICENSE_HOST || host.endsWith(`.${TRUSTED_LICENSE_HOST}`);
    if (!trusted || parsed.protocol !== 'https:') return DEFAULT_LICENSE_SERVER_URL;
    return parsed.origin;
  } catch {
    return DEFAULT_LICENSE_SERVER_URL;
  }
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
    const modB64Url = await resolvePublicKeyModulusB64Url();
    if (!modB64Url) return false;
    const key = await crypto.subtle.importKey(
      'jwk',
      {
        kty: 'RSA',
        n: modB64Url,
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

async function deriveStorageAesKey(): Promise<CryptoKey> {
  const mid = await getMachineId();
  const mat = new TextEncoder().encode(`WmsMac.LicStore.v3|${mid}|${LICENSE_PRODUCT_CODE}`);
  const hash = await crypto.subtle.digest('SHA-256', mat);
  return crypto.subtle.importKey('raw', hash, { name: 'AES-GCM' }, false, ['encrypt', 'decrypt']);
}

async function sealMachinePayload(plaintext: string): Promise<string> {
  const key = await deriveStorageAesKey();
  const iv = crypto.getRandomValues(new Uint8Array(12));
  const data = new TextEncoder().encode(plaintext);
  const ct = new Uint8Array(await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, key, data));
  const combined = new Uint8Array(iv.length + ct.length);
  combined.set(iv, 0);
  combined.set(ct, iv.length);
  return `${ENVELOPE_PREFIX}${bytesToBase64(combined)}`;
}

async function openMachinePayload(stored: string): Promise<string | null> {
  if (!stored || !stored.startsWith(ENVELOPE_PREFIX)) return null;
  try {
    const combined = base64ToBytes(stored.slice(ENVELOPE_PREFIX.length));
    if (combined.length < 28) return null;
    const iv = combined.slice(0, 12);
    const ct = combined.slice(12);
    const key = await deriveStorageAesKey();
    const plain = await crypto.subtle.decrypt({ name: 'AES-GCM', iv }, key, ct);
    return new TextDecoder().decode(plain);
  } catch {
    return null;
  }
}

async function readShadowLastSeenMs(): Promise<number | null> {
  try {
    const raw = await invoke<string | null>('read_store_file', { filename: 'app_license_sync' });
    if (!raw) return null;
    const plain = await openMachinePayload(raw.trim());
    if (!plain) return null;
    const ts = Date.parse(plain);
    return Number.isNaN(ts) ? null : ts;
  } catch {
    return null;
  }
}

async function writeShadowLastSeenUtc(isoUtc: string): Promise<void> {
  try {
    const incoming = Date.parse(isoUtc);
    if (Number.isNaN(incoming)) return;
    const existing = await readShadowLastSeenMs();
    const best = existing !== null && existing > incoming ? new Date(existing).toISOString().replace(/\.\d+Z$/, 'Z') : isoUtc;
    const sealed = await sealMachinePayload(best);
    await invoke('write_store_file', { filename: 'app_license_sync', content: sealed });
  } catch {
  }
}

async function loadLocalCertificate(): Promise<AppLicenseCertificate | null> {
  try {
    const raw = await invoke<string | null>('read_store_file', { filename: 'app_license' });
    if (raw && raw.trim()) {
      let jsonStr: string | null = null;
      let migrated = false;
      if (raw.trim().startsWith(ENVELOPE_PREFIX)) {
        jsonStr = await openMachinePayload(raw.trim());
      } else if (raw.trim().startsWith('{')) {
        jsonStr = raw.trim();
        migrated = true;
      }
      if (jsonStr) {
        const parsed = JSON.parse(jsonStr) as AppLicenseCertificate;
        if (parsed && parsed.licenseKey) {
          currentCert = parsed;
          if (migrated && (await verifyCertificateSignature(parsed))) {
            await saveLocalCertificate(parsed);
          }
          return parsed;
        }
      }
    }
  } catch {
  }
  try {
    const legacy = localStorage.getItem('wms_macos_license');
    if (legacy) {
      localStorage.removeItem('wms_macos_license');
      const parsed = JSON.parse(legacy) as AppLicenseCertificate;
      if (parsed && parsed.licenseKey && (await verifyCertificateSignature(parsed))) {
        await saveLocalCertificate(parsed);
        return parsed;
      }
    }
  } catch {
  }
  currentCert = null;
  return null;
}

async function saveLocalCertificate(cert: AppLicenseCertificate | null): Promise<void> {
  currentCert = cert;
  try {
    localStorage.removeItem('wms_macos_license');
  } catch {
  }
  if (!cert) {
    try {
      await invoke('write_store_file', { filename: 'app_license', content: '' });
    } catch {
    }
    return;
  }
  const normalized: AppLicenseCertificate = {
    ...cert,
    serverUrl: normalizeServerUrl(cert.serverUrl),
  };
  currentCert = normalized;
  try {
    const sealed = await sealMachinePayload(JSON.stringify(normalized));
    await invoke('write_store_file', { filename: 'app_license', content: sealed });
    if (normalized.lastSeenUtc) {
      await writeShadowLastSeenUtc(normalized.lastSeenUtc);
    }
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
  const shadowLastSeen = await readShadowLastSeenMs();
  if (
    (!Number.isNaN(lastSeen) && now < lastSeen - 2 * 3600 * 1000) ||
    (shadowLastSeen !== null && now < shadowLastSeen - 2 * 3600 * 1000)
  ) {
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
