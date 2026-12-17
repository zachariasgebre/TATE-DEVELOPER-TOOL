import { useEffect, useMemo, useState } from 'react';
import QRCode from 'qrcode';
import { Check, Copy, RefreshCw, ShieldAlert, ShieldCheck } from 'lucide-react';
import {
  generateEd25519KeyPair,
  isValidUuid,
  KeyPairBundle,
  signActivationToken,
  TokenPayload,
  verifyActivationTokenOffline,
  VerifyOutcome,
} from '../utils/ed25519Token';

interface IssuedRecord {
  tokenId: string;
  installationId: string;
  platform: 'android' | 'ios';
  issuedAtUtc: string;
  expiresAtUtc: string | null;
  status: 'PendingConfirmation' | 'Confirmed' | 'Revoked' | 'Superseded';
  tokenString: string;
  payloadJson: string;
}

export function OfflineTokenWorkbench() {
  const [keyPair, setKeyPair] = useState<KeyPairBundle | null>(null);
  const [maxLimit, setMaxLimit] = useState<number>(100);
  const [records, setRecords] = useState<IssuedRecord[]>([]);
  const [revokedTokenIds, setRevokedTokenIds] = useState<Set<string>>(new Set());

  const [uuidInput, setUuidInput] = useState<string>(() => crypto.randomUUID());
  const [platform, setPlatform] = useState<'android' | 'ios'>('android');
  const [useExpiry, setUseExpiry] = useState<boolean>(false);
  const [expiryDays, setExpiryDays] = useState<number>(365);
  const [issueError, setIssueError] = useState<string | null>(null);

  const [activeRecord, setActiveRecord] = useState<IssuedRecord | null>(null);
  const [qrDataUrl, setQrDataUrl] = useState<string>('');
  const [copiedToken, setCopiedToken] = useState<boolean>(false);

  // Offline driver verifier inputs
  const [verifyTokenInput, setVerifyTokenInput] = useState<string>('');
  const [verifyUuidInput, setVerifyUuidInput] = useState<string>('');
  const [verifyOutcome, setVerifyOutcome] = useState<VerifyOutcome | null>(null);

  useEffect(() => {
    let active = true;
    generateEd25519KeyPair().then((bundle) => {
      if (active) setKeyPair(bundle);
    });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    if (!activeRecord) {
      setQrDataUrl('');
      return;
    }
    QRCode.toDataURL(activeRecord.tokenString, { width: 200, margin: 1 })
      .then(setQrDataUrl)
      .catch(() => setQrDataUrl(''));
  }, [activeRecord]);

  const activeSeatCount = useMemo(
    () => records.filter((r) => r.status === 'PendingConfirmation' || r.status === 'Confirmed').length,
    [records]
  );

  const remainingCapacity = Math.max(0, maxLimit - activeSeatCount);

  const handleIssueToken = async (allowReissue: boolean) => {
    setIssueError(null);
    if (!keyPair) return;

    const normalizedUuid = uuidInput.trim().toLowerCase();
    if (!isValidUuid(normalizedUuid)) {
      setIssueError('Enter a valid RFC 4122 installation UUID.');
      return;
    }

    const existingActive = records.find(
      (r) =>
        r.installationId === normalizedUuid &&
        (r.status === 'PendingConfirmation' || r.status === 'Confirmed')
    );

    if (existingActive && !allowReissue) {
      setIssueError(
        `Duplicate installation blocked: ${normalizedUuid} already holds active Token ID ${existingActive.tokenId}. Click Explicit Reissue to supersede it.`
      );
      return;
    }

    if (!existingActive && activeSeatCount >= maxLimit) {
      setIssueError(
        `Installation limit reached (${activeSeatCount} of ${maxLimit}). Increase the limit or revoke an authorization.`
      );
      return;
    }

    const now = new Date();
    const expiresAt = useExpiry
      ? new Date(now.getTime() + Math.max(1, expiryDays) * 86400 * 1000).toISOString()
      : null;

    const tokenId = crypto.randomUUID();
    const payload: TokenPayload = {
      schema_version: 1,
      token_id: tokenId,
      installation_id: normalizedUuid,
      platform,
      issued_at_utc: now.toISOString(),
      expires_at_utc: expiresAt,
      status: 'authorized',
      key_id: keyPair.keyId,
    };

    const signed = await signActivationToken(payload, keyPair.secretKeyBytes);
    const newRecord: IssuedRecord = {
      tokenId,
      installationId: normalizedUuid,
      platform,
      issuedAtUtc: payload.issued_at_utc,
      expiresAtUtc: expiresAt,
      status: 'PendingConfirmation',
      tokenString: signed.tokenString,
      payloadJson: signed.payloadJson,
    };

    if (existingActive) {
      setRevokedTokenIds((prev) => new Set(prev).add(existingActive.tokenId));
      setRecords((prev) => [
        newRecord,
        ...prev.map((r) => (r.tokenId === existingActive.tokenId ? { ...r, status: 'Superseded' as const } : r)),
      ]);
    } else {
      setRecords((prev) => [newRecord, ...prev]);
    }

    setActiveRecord(newRecord);
    setVerifyTokenInput(newRecord.tokenString);
    setVerifyUuidInput(newRecord.installationId);
    setVerifyOutcome(null);
  };

  const handleRevoke = (tokenId: string) => {
    setRevokedTokenIds((prev) => new Set(prev).add(tokenId));
    setRecords((prev) => prev.map((r) => (r.tokenId === tokenId ? { ...r, status: 'Revoked' } : r)));
  };

  const handleConfirmOffline = (tokenId: string) => {
    setRecords((prev) =>
      prev.map((r) => (r.tokenId === tokenId && r.status === 'PendingConfirmation' ? { ...r, status: 'Confirmed' } : r))
    );
  };

  const handleRunVerification = async () => {
    if (!keyPair) return;
    const outcome = await verifyActivationTokenOffline(
      verifyTokenInput,
      keyPair.publicKeyBase64,
      verifyUuidInput,
      revokedTokenIds
    );
    setVerifyOutcome(outcome);
  };

  const handleTamperSignature = () => {
    const parts = verifyTokenInput.split('.');
    if (parts.length !== 3) return;
    const first = parts[2][0] === 'A' ? 'B' : 'A';
    setVerifyTokenInput(`${parts[0]}.${parts[1]}.${first}${parts[2].slice(1)}`);
  };

  const handleCopyToken = async () => {
    if (!activeRecord) return;
    await navigator.clipboard.writeText(activeRecord.tokenString);
    setCopiedToken(true);
    window.setTimeout(() => setCopiedToken(false), 1800);
  };

  return (
    <div className="space-y-6">
      {/* KPI Capacity Strip */}
      <div className="grid grid-cols-2 lg:grid-cols-4 border border-slate-200 rounded-lg bg-white divide-y lg:divide-y-0 lg:divide-x divide-slate-200">
        <div className="p-4">
          <div className="text-xs text-slate-500">Total Authorizations Issued</div>
          <div className="text-2xl font-bold text-slate-900 mt-1 tabular-nums">{records.length}</div>
        </div>
        <div className="p-4">
          <div className="text-xs text-slate-500">Maximum Installation Limit</div>
          <div className="flex items-center gap-2 mt-1">
            <input
              type="number"
              min={1}
              value={maxLimit}
              onChange={(e) => setMaxLimit(Math.max(1, Number(e.target.value) || 1))}
              className="w-24 px-2 py-1 text-lg font-bold text-slate-900 border border-slate-200 rounded tabular-nums"
            />
          </div>
        </div>
        <div className="p-4">
          <div className="text-xs text-slate-500">Remaining Capacity</div>
          <div className="text-2xl font-bold text-blue-700 mt-1 tabular-nums">{remainingCapacity}</div>
        </div>
        <div className="p-4">
          <div className="text-xs text-slate-500">Revoked / Superseded Locally</div>
          <div className="text-2xl font-bold text-slate-900 mt-1 tabular-nums">{revokedTokenIds.size}</div>
        </div>
      </div>

      {/* Embedded Public Key Info */}
      <div className="border border-slate-200 rounded-lg bg-white p-5">
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
          <div>
            <h2 className="text-base font-semibold text-slate-900">Session Ed25519 Verification Authority</h2>
            <p className="text-xs text-slate-500 mt-1">
              Matches the exact <code className="font-mono">TATE1.&lt;payload&gt;.&lt;signature&gt;</code> contract implemented in <code className="font-mono">Ed25519SigningService.cs</code>.
            </p>
          </div>
          <button
            type="button"
            onClick={() => generateEd25519KeyPair().then((b) => { setKeyPair(b); setVerifyOutcome(null); })}
            className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 border border-slate-200 rounded-md hover:bg-slate-50 whitespace-nowrap shrink-0 cursor-pointer"
          >
            <RefreshCw className="w-3.5 h-3.5" />
            <span>New Test Keypair</span>
          </button>
        </div>

        <div className="grid grid-cols-1 md:grid-cols-2 gap-4 mt-4">
          <div>
            <div className="text-xs font-medium text-slate-600 mb-1">Key ID</div>
            <div className="px-3 py-2 bg-slate-50 border border-slate-200 rounded text-xs font-mono text-slate-800 truncate">
              {keyPair?.keyId ?? 'Generating...'}
            </div>
          </div>
          <div>
            <div className="text-xs font-medium text-slate-600 mb-1">Embedded Driver Public Key (Base64)</div>
            <div className="px-3 py-2 bg-slate-50 border border-slate-200 rounded text-xs font-mono text-slate-800 truncate">
              {keyPair?.publicKeyBase64 ?? 'Generating...'}
            </div>
          </div>
        </div>
      </div>

      {/* Main Split: Token Issuance + Offline Driver Verification */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6 items-start">
        {/* Left: Issue Token */}
        <div className="border border-slate-200 rounded-lg bg-white p-5 space-y-4">
          <h3 className="text-base font-semibold text-slate-900">1. Sign Installation Authorization</h3>

          <div>
            <label className="block text-xs font-medium text-slate-700 mb-1">TATE Installation UUID</label>
            <div className="flex gap-2">
              <input
                type="text"
                value={uuidInput}
                onChange={(e) => setUuidInput(e.target.value)}
                className="flex-1 px-3 py-2 text-xs font-mono border border-slate-200 rounded-md focus:outline-none focus:ring-2 focus:ring-blue-600"
              />
              <button
                type="button"
                onClick={() => setUuidInput(crypto.randomUUID())}
                className="px-3 py-2 text-xs font-medium text-slate-700 border border-slate-200 rounded-md hover:bg-slate-50 whitespace-nowrap shrink-0 cursor-pointer"
              >
                New UUID
              </button>
            </div>
          </div>

          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-medium text-slate-700 mb-1">Platform</label>
              <div className="flex p-1 bg-slate-100 rounded-md">
                {(['android', 'ios'] as const).map((p) => (
                  <button
                    key={p}
                    type="button"
                    onClick={() => setPlatform(p)}
                    className={`flex-1 py-1.5 text-xs font-medium rounded transition-colors cursor-pointer ${
                      platform === p ? 'bg-white text-slate-900 shadow-xs' : 'text-slate-600'
                    }`}
                  >
                    {p === 'android' ? 'Android' : 'iOS'}
                  </button>
                ))}
              </div>
            </div>

            <div>
              <label className="block text-xs font-medium text-slate-700 mb-1">Optional Expiry (Days)</label>
              <div className="flex items-center gap-2">
                <input
                  type="checkbox"
                  checked={useExpiry}
                  onChange={(e) => setUseExpiry(e.target.checked)}
                  className="h-4 w-4 accent-blue-700"
                />
                <input
                  type="number"
                  min={1}
                  disabled={!useExpiry}
                  value={expiryDays}
                  onChange={(e) => setExpiryDays(Number(e.target.value) || 1)}
                  className="w-24 px-2.5 py-1.5 text-xs border border-slate-200 rounded-md disabled:bg-slate-50 tabular-nums"
                />
              </div>
            </div>
          </div>

          {issueError && (
            <div className="p-3 bg-red-50 border border-red-200 rounded-md text-xs text-red-800 space-y-2">
              <div>{issueError}</div>
              {issueError.includes('Duplicate') && (
                <button
                  type="button"
                  onClick={() => handleIssueToken(true)}
                  className="px-3 py-1.5 text-xs font-medium bg-white border border-red-300 text-red-900 rounded hover:bg-red-50 cursor-pointer"
                >
                  Explicitly Reissue &amp; Supersede Prior Token
                </button>
              )}
            </div>
          )}

          <button
            type="button"
            onClick={() => handleIssueToken(false)}
            className="w-full py-2.5 px-4 text-sm font-semibold text-white bg-blue-700 hover:bg-blue-800 rounded-md transition-colors cursor-pointer"
          >
            Sign &amp; Issue Activation Token
          </button>

          {activeRecord && (
            <div className="pt-4 border-t border-slate-200 space-y-3">
              <div className="flex flex-col sm:flex-row gap-4 items-start">
                {qrDataUrl && (
                  <img
                    src={qrDataUrl}
                    alt="Signed TATE activation QR code"
                    className="w-36 h-36 border border-slate-200 rounded p-1.5 bg-white shrink-0"
                  />
                )}
                <div className="flex-1 min-w-0 space-y-2">
                  <div className="text-xs text-slate-500">
                    Token ID <span className="font-mono text-slate-800">{activeRecord.tokenId}</span>
                  </div>
                  <textarea
                    readOnly
                    value={activeRecord.tokenString}
                    rows={4}
                    className="w-full p-2 text-xs font-mono bg-slate-50 border border-slate-200 rounded-md text-slate-800"
                  />
                  <button
                    type="button"
                    onClick={handleCopyToken}
                    className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 border border-slate-200 rounded-md hover:bg-slate-50 cursor-pointer"
                  >
                    {copiedToken ? <Check className="w-3.5 h-3.5 text-emerald-600" /> : <Copy className="w-3.5 h-3.5" />}
                    <span>{copiedToken ? 'Copied Token' : 'Copy Signed Token'}</span>
                  </button>
                </div>
              </div>
            </div>
          )}
        </div>

        {/* Right: Offline Driver Verifier */}
        <div className="border border-slate-200 rounded-lg bg-white p-5 space-y-4">
          <h3 className="text-base font-semibold text-slate-900">2. Simulate Offline Driver App Verification</h3>
          <p className="text-xs text-slate-500">
            Tests offline Ed25519 signature verification using only the embedded public key, device UUID binding, expiry, and local revocation status.
          </p>

          <div>
            <label className="block text-xs font-medium text-slate-700 mb-1">Device Installation UUID</label>
            <div className="flex gap-2">
              <input
                type="text"
                value={verifyUuidInput}
                onChange={(e) => setVerifyUuidInput(e.target.value)}
                placeholder="Paste driver device UUID"
                className="flex-1 px-3 py-2 text-xs font-mono border border-slate-200 rounded-md"
              />
              <button
                type="button"
                onClick={() => setVerifyUuidInput(crypto.randomUUID())}
                className="px-3 py-2 text-xs font-medium text-slate-700 border border-slate-200 rounded-md hover:bg-slate-50 whitespace-nowrap shrink-0 cursor-pointer"
              >
                Mismatch UUID
              </button>
            </div>
          </div>

          <div>
            <label className="block text-xs font-medium text-slate-700 mb-1">Signed Token String</label>
            <textarea
              rows={4}
              value={verifyTokenInput}
              onChange={(e) => setVerifyTokenInput(e.target.value)}
              placeholder="Paste TATE1.<payload>.<signature> token"
              className="w-full p-2.5 text-xs font-mono border border-slate-200 rounded-md"
            />
          </div>

          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              onClick={handleRunVerification}
              className="px-4 py-2 text-xs font-semibold text-white bg-slate-900 hover:bg-slate-800 rounded-md cursor-pointer"
            >
              Verify Token Offline
            </button>
            <button
              type="button"
              onClick={handleTamperSignature}
              disabled={!verifyTokenInput}
              className="px-3 py-2 text-xs font-medium text-slate-700 border border-slate-200 rounded-md hover:bg-slate-50 disabled:opacity-50 cursor-pointer"
            >
              Corrupt Signature Byte
            </button>
          </div>

          {verifyOutcome && (
            <div
              className={`p-3.5 rounded-md border text-xs space-y-2 ${
                verifyOutcome.isValid
                  ? 'bg-emerald-50 border-emerald-200 text-emerald-900'
                  : 'bg-red-50 border-red-200 text-red-900'
              }`}
            >
              <div className="flex items-center gap-2 font-semibold">
                {verifyOutcome.isValid ? (
                  <ShieldCheck className="w-4 h-4 text-emerald-700 shrink-0" />
                ) : (
                  <ShieldAlert className="w-4 h-4 text-red-700 shrink-0" />
                )}
                <span>{verifyOutcome.isValid ? 'Signature & Binding Verified' : 'Verification Rejected'}</span>
              </div>
              <div>{verifyOutcome.message}</div>
              {verifyOutcome.payload && (
                <pre className="p-2 bg-white/80 border border-slate-200 rounded text-[11px] font-mono text-slate-800 overflow-x-auto">
                  {JSON.stringify(verifyOutcome.payload, null, 2)}
                </pre>
              )}
            </div>
          )}
        </div>
      </div>

      {/* Issued Records Table */}
      <div className="border border-slate-200 rounded-lg bg-white overflow-hidden">
        <div className="px-5 py-3 border-b border-slate-200 flex items-center justify-between">
          <h3 className="text-sm font-semibold text-slate-900">Issued Authorizations Ledger</h3>
          <span className="text-xs text-slate-500">
            Offline Boundary: Pending tokens await manual confirmation from a driver exchange
          </span>
        </div>

        {records.length === 0 ? (
          <div className="p-8 text-center text-sm text-slate-500">
            No test tokens issued in this browser session yet. Issue a token above to inspect the ledger and test revocation.
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse text-xs">
              <thead>
                <tr className="border-b border-slate-200 bg-slate-50 text-slate-600">
                  <th className="py-2.5 px-4 font-medium">Installation ID</th>
                  <th className="py-2.5 px-4 font-medium">Platform</th>
                  <th className="py-2.5 px-4 font-medium">Token ID</th>
                  <th className="py-2.5 px-4 font-medium">Status</th>
                  <th className="py-2.5 px-4 font-medium text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {records.map((rec) => (
                  <tr key={rec.tokenId} className="hover:bg-slate-50">
                    <td className="py-2.5 px-4 font-mono text-slate-800">{rec.installationId}</td>
                    <td className="py-2.5 px-4 capitalize text-slate-700">{rec.platform}</td>
                    <td className="py-2.5 px-4 font-mono text-slate-600">{rec.tokenId}</td>
                    <td className="py-2.5 px-4 font-medium">
                      <span
                        className={
                          rec.status === 'Confirmed'
                            ? 'text-emerald-700'
                            : rec.status === 'Revoked'
                              ? 'text-red-700'
                              : rec.status === 'Superseded'
                                ? 'text-slate-500'
                                : 'text-amber-700'
                        }
                      >
                        {rec.status}
                      </span>
                    </td>
                    <td className="py-2.5 px-4 text-right space-x-2 whitespace-nowrap">
                      {rec.status === 'PendingConfirmation' && (
                        <button
                          type="button"
                          onClick={() => handleConfirmOffline(rec.tokenId)}
                          className="text-blue-700 hover:underline font-medium cursor-pointer"
                        >
                          Confirm Offline
                        </button>
                      )}
                      {rec.status !== 'Revoked' && (
                        <button
                          type="button"
                          onClick={() => handleRevoke(rec.tokenId)}
                          className="text-red-700 hover:underline font-medium cursor-pointer"
                        >
                          Revoke
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
