import * as ed from '@noble/ed25519';

export interface TokenPayload {
  schema_version: number;
  token_id: string;
  installation_id: string;
  platform: 'android' | 'ios';
  issued_at_utc: string;
  expires_at_utc: string | null;
  status: string;
  key_id: string;
}

export interface KeyPairBundle {
  secretKeyBytes: Uint8Array;
  publicKeyBytes: Uint8Array;
  publicKeyBase64: string;
  fingerprintHex: string;
  keyId: string;
}

export interface VerifyOutcome {
  isValid: boolean;
  message: string;
  payload: TokenPayload | null;
  isExpired: boolean;
  isRevokedLocally: boolean;
}

const UUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function isValidUuid(value: string): boolean {
  return UUID_REGEX.test(value.trim());
}

export function base64UrlEncode(bytes: Uint8Array): string {
  let binary = '';
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export function base64UrlDecode(str: string): Uint8Array {
  let padded = str.replace(/-/g, '+').replace(/_/g, '/');
  const rem = padded.length % 4;
  if (rem === 2) padded += '==';
  else if (rem === 3) padded += '=';
  else if (rem !== 0) throw new Error('Invalid Base64Url length');

  const binary = atob(padded);
  const out = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    out[i] = binary.charCodeAt(i);
  }
  return out;
}

export function bytesToBase64(bytes: Uint8Array): string {
  let binary = '';
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  return btoa(binary);
}

export function base64ToBytes(b64: string): Uint8Array {
  const binary = atob(b64.trim());
  const out = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    out[i] = binary.charCodeAt(i);
  }
  return out;
}

export async function generateEd25519KeyPair(): Promise<KeyPairBundle> {
  const secretKeyBytes = ed.utils.randomSecretKey();
  const publicKeyBytes = await ed.getPublicKeyAsync(secretKeyBytes);
  const digest = await crypto.subtle.digest('SHA-256', publicKeyBytes.buffer as ArrayBuffer);
  const fpBytes = new Uint8Array(digest);
  const fingerprintHex = Array.from(fpBytes)
    .map((b) => b.toString(16).padStart(2, '0'))
    .join('')
    .toUpperCase();

  return {
    secretKeyBytes,
    publicKeyBytes,
    publicKeyBase64: bytesToBase64(publicKeyBytes),
    fingerprintHex,
    keyId: `tate-ed25519-${fingerprintHex.slice(0, 12).toLowerCase()}`,
  };
}

export async function signActivationToken(
  payload: TokenPayload,
  secretKeyBytes: Uint8Array
): Promise<{ tokenString: string; payloadJson: string; signatureBase64Url: string }> {
  const payloadJson = JSON.stringify(payload);
  const payloadBytes = new TextEncoder().encode(payloadJson);
  const payloadB64Url = base64UrlEncode(payloadBytes);
  const signingInput = new TextEncoder().encode(`TATE1.${payloadB64Url}`);
  const signatureBytes = await ed.signAsync(signingInput, secretKeyBytes);
  const signatureBase64Url = base64UrlEncode(signatureBytes);
  return {
    tokenString: `TATE1.${payloadB64Url}.${signatureBase64Url}`,
    payloadJson,
    signatureBase64Url,
  };
}

export async function verifyActivationTokenOffline(
  tokenString: string,
  publicKeyBase64: string,
  expectedInstallationId: string,
  revokedTokenIds: Set<string>,
  now: Date = new Date()
): Promise<VerifyOutcome> {
  const trimmed = tokenString.trim();
  if (!trimmed) {
    return { isValid: false, message: 'Token string is empty.', payload: null, isExpired: false, isRevokedLocally: false };
  }

  const parts = trimmed.split('.');
  if (parts.length !== 3 || parts[0] !== 'TATE1') {
    return {
      isValid: false,
      message: 'Invalid envelope format. Expected TATE1.<payload>.<signature>.',
      payload: null,
      isExpired: false,
      isRevokedLocally: false,
    };
  }

  let publicKeyBytes: Uint8Array;
  let payloadBytes: Uint8Array;
  let signatureBytes: Uint8Array;
  try {
    publicKeyBytes = base64ToBytes(publicKeyBase64);
    payloadBytes = base64UrlDecode(parts[1]);
    signatureBytes = base64UrlDecode(parts[2]);
  } catch {
    return {
      isValid: false,
      message: 'Malformed Base64 or Base64Url encoding in token or public key.',
      payload: null,
      isExpired: false,
      isRevokedLocally: false,
    };
  }

  if (publicKeyBytes.length !== 32 || signatureBytes.length !== 64) {
    return {
      isValid: false,
      message: 'Invalid Ed25519 key or signature byte length.',
      payload: null,
      isExpired: false,
      isRevokedLocally: false,
    };
  }

  const signingInput = new TextEncoder().encode(`${parts[0]}.${parts[1]}`);
  const sigValid = await ed.verifyAsync(signatureBytes, signingInput, publicKeyBytes);
  if (!sigValid) {
    return {
      isValid: false,
      message: 'Ed25519 digital signature verification failed.',
      payload: null,
      isExpired: false,
      isRevokedLocally: false,
    };
  }

  let payload: TokenPayload;
  try {
    payload = JSON.parse(new TextDecoder().decode(payloadBytes)) as TokenPayload;
  } catch {
    return {
      isValid: false,
      message: 'Token payload JSON is malformed.',
      payload: null,
      isExpired: false,
      isRevokedLocally: false,
    };
  }

  if (
    !isValidUuid(expectedInstallationId) ||
    !isValidUuid(payload.installation_id) ||
    expectedInstallationId.trim().toLowerCase() !== payload.installation_id.trim().toLowerCase()
  ) {
    return {
      isValid: false,
      message: 'Installation UUID mismatch: token is bound to a different installation.',
      payload,
      isExpired: false,
      isRevokedLocally: false,
    };
  }

  if (payload.expires_at_utc) {
    const exp = Date.parse(payload.expires_at_utc);
    if (!Number.isNaN(exp) && now.getTime() > exp) {
      return {
        isValid: false,
        message: `Activation token expired at ${payload.expires_at_utc}.`,
        payload,
        isExpired: true,
        isRevokedLocally: false,
      };
    }
  }

  if (revokedTokenIds.has(payload.token_id)) {
    return {
      isValid: false,
      message: 'Token ID is present in local revocation records.',
      payload,
      isExpired: false,
      isRevokedLocally: true,
    };
  }

  return {
    isValid: true,
    message: 'Valid Ed25519 activation token.',
    payload,
    isExpired: false,
    isRevokedLocally: false,
  };
}
