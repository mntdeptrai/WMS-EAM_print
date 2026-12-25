import { invoke } from '@tauri-apps/api/core';

export const LICENSE_PRODUCT_CODE = 'WMS_DESKTOP';
export const LICENSE_APP_VERSION = '2.0.0';
export const DEFAULT_LICENSE_SERVER_URL = 'https://nhatminh.tech';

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

interface LicenseStateSnapshot {
  machineId: string;
  certificate: AppLicenseCertificate | null;
  offlineGraceMode: boolean;
}

interface LicenseActionResult {
  ok: boolean;
  message: string;
  certificate: AppLicenseCertificate | null;
  offlineGraceMode: boolean;
}

interface LicenseWaitResult {
  ok: boolean;
  pending: boolean;
  message: string;
  certificate: AppLicenseCertificate | null;
  offlineGraceMode: boolean;
}

interface LicenseVerifyResult {
  ok: boolean;
  revoked: boolean;
  message: string;
  certificate: AppLicenseCertificate | null;
  offlineGraceMode: boolean;
}

interface LicenseStartupResult {
  ok: boolean;
  reason: string;
  certificate: AppLicenseCertificate | null;
  offlineGraceMode: boolean;
}

let cachedMachineId = '';
let currentCert: AppLicenseCertificate | null = null;
let offlineGraceMode = false;

function syncCache(cert: AppLicenseCertificate | null, offline: boolean): void {
  currentCert = cert;
  offlineGraceMode = offline;
}

export async function getMachineId(): Promise<string> {
  if (cachedMachineId) return cachedMachineId;
  const snap = await invoke<LicenseStateSnapshot>('license_get_state');
  cachedMachineId = snap.machineId;
  syncCache(snap.certificate, snap.offlineGraceMode);
  return cachedMachineId;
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
): Promise<{ ok: boolean; message: string }> {
  const res = await invoke<LicenseActionResult>('license_activate', {
    licenseKey: licenseKey.trim(),
  });
  if (res.ok) {
    syncCache(res.certificate, res.offlineGraceMode);
  }
  return { ok: res.ok, message: res.message };
}

export async function activateByMachineOnline(): Promise<{ ok: boolean; message: string }> {
  const res = await invoke<LicenseActionResult>('license_activate_by_machine');
  if (res.ok) {
    syncCache(res.certificate, res.offlineGraceMode);
  }
  return { ok: res.ok, message: res.message };
}

export async function waitForMachineActivationOnline(
  timeoutMs = 10000,
): Promise<{ ok: boolean; pending: boolean; message: string }> {
  const res = await invoke<LicenseWaitResult>('license_wait_activation', { timeoutMs });
  if (res.ok) {
    syncCache(res.certificate, res.offlineGraceMode);
  }
  return { ok: res.ok, pending: res.pending, message: res.message };
}

export async function reverifyOnline(): Promise<{ ok: boolean; revoked: boolean; message: string }> {
  const res = await invoke<LicenseVerifyResult>('license_reverify');
  syncCache(res.certificate, res.offlineGraceMode);
  return { ok: res.ok, revoked: res.revoked, message: res.message };
}

export async function validateLicenseOnStartup(): Promise<{ ok: boolean; reason: string }> {
  const res = await invoke<LicenseStartupResult>('license_validate_startup');
  syncCache(res.certificate, res.offlineGraceMode);
  return { ok: res.ok, reason: res.reason };
}

export async function deactivateOnline(): Promise<{ ok: boolean; message: string }> {
  const res = await invoke<LicenseActionResult>('license_deactivate');
  syncCache(null, false);
  return { ok: res.ok, message: res.message };
}
