import { useState } from 'react';
import { Check, Copy } from 'lucide-react';

interface CommandBlockProps {
  title: string;
  description: string;
  command: string;
}

function CommandBlock({ title, description, command }: CommandBlockProps) {
  const [copied, setCopied] = useState(false);

  const handleCopy = async () => {
    await navigator.clipboard.writeText(command);
    setCopied(true);
    window.setTimeout(() => setCopied(false), 1800);
  };

  return (
    <div className="border border-slate-200 rounded-lg bg-white p-5 space-y-3">
      <div className="flex items-start justify-between gap-4">
        <div>
          <h3 className="text-sm font-semibold text-slate-900">{title}</h3>
          <p className="text-xs text-slate-500 mt-1">{description}</p>
        </div>
        <button
          type="button"
          onClick={handleCopy}
          className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 border border-slate-200 rounded-md hover:bg-slate-50 whitespace-nowrap shrink-0 cursor-pointer"
        >
          {copied ? <Check className="w-3.5 h-3.5 text-emerald-600" /> : <Copy className="w-3.5 h-3.5" />}
          <span>{copied ? 'Copied' : 'Copy'}</span>
        </button>
      </div>
      <pre className="p-3.5 bg-slate-950 text-slate-100 rounded-md text-xs font-mono overflow-x-auto leading-relaxed">
        {command}
      </pre>
    </div>
  );
}

export function ArchitectureAndBuildView() {
  return (
    <div className="space-y-6">
      <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
        <div className="border border-slate-200 rounded-lg bg-white p-5 space-y-3">
          <h2 className="text-base font-semibold text-slate-900">Cryptographic &amp; Persistence Guarantees</h2>
          <ul className="space-y-2 text-xs text-slate-600 leading-relaxed list-disc pl-4">
            <li>
              <strong className="text-slate-900">Single Administrator Account:</strong> Enforced in SQLite via{' '}
              <code className="font-mono">CHECK (id = 1)</code> on <code className="font-mono">admin_account</code>, hashed with Argon2id (64 MiB, 3 iterations, 16-byte random salt) and constant-time verification.
            </li>
            <li>
              <strong className="text-slate-900">Windows DPAPI Key Protection:</strong> The Ed25519 private signing key is encrypted via{' '}
              <code className="font-mono">ProtectedData.Protect(..., DataProtectionScope.CurrentUser)</code>, never exported, never silently replaced, and zeroed immediately after signing.
            </li>
            <li>
              <strong className="text-slate-900">Duplicate &amp; Capacity Enforcement:</strong> Partial unique SQLite index blocks duplicate active/pending UUIDs unless explicitly superseded via Reissue.
            </li>
            <li>
              <strong className="text-slate-900">Offline Revocation Honesty:</strong> Local revocation records do not claim remote instant phone deactivation; they persist locally and block future re-verification exchanges.
            </li>
          </ul>
        </div>

        <div className="border border-slate-200 rounded-lg bg-white p-5 space-y-3">
          <h2 className="text-base font-semibold text-slate-900">WPF Screens &amp; Unit Test Coverage</h2>
          <ul className="space-y-2 text-xs text-slate-600 leading-relaxed list-disc pl-4">
            <li>
              <strong className="text-slate-900">WPF Interfaces:</strong> Initial Setup Wizard, Administrator Login &amp; Inactivity Lock, Main Dashboard, Generate Activation + QR Code, Searchable Installations Table, Details Modal, Activation Limits, Security &amp; Keys, and About.
            </li>
            <li>
              <strong className="text-slate-900">Database Protection:</strong> Local SQLite WAL database under{' '}
              <code className="font-mono">%LocalAppData%\TATE\DeveloperActivationManager\</code> with an active shared handle lock while open and verified SQLite backup export.
            </li>
            <li>
              <strong className="text-slate-900">xUnit Test Suite:</strong> Verifies valid Ed25519 signatures, tampered signatures/payloads, UUID mismatches, expiry checks, duplicate rejection &amp; reissue, limit enforcement, non-destructive limit reduction, password auth, and revocations.
            </li>
          </ul>
        </div>
      </div>

      <CommandBlock
        title="1. Build Solution & Run Automated xUnit Tests (Windows PowerShell)"
        description="Restores NuGet dependencies (BouncyCastle, Microsoft.Data.Sqlite, ProtectedData, QRCoder, xUnit), compiles Release binaries, and executes all cryptographic and business-rule tests."
        command={`dotnet restore TateActivationManager.sln
dotnet build TateActivationManager.sln -c Release
dotnet test TateActivationManager.sln -c Release --verbosity normal`}
      />

      <CommandBlock
        title="2. Publish Self-Contained Single-File Windows Release"
        description="Bundles .NET 10, WPF, and native SQLite libraries into a standalone executable requiring zero pre-installed .NET runtime on the target Windows PC."
        command={`dotnet publish src\\TateActivationManager.App\\TateActivationManager.App.csproj \`
  -c Release \`
  -r win-x64 \`
  --self-contained true \`
  -p:PublishSingleFile=true \`
  -p:IncludeNativeLibrariesForSelfExtract=true \`
  -p:EnableCompressionInSingleFile=true \`
  -o publish\\win-x64`}
      />

      <CommandBlock
        title="3. Package Standalone Windows Executable Installer (.exe via Inno Setup 6)"
        description="Compiles installer\\TateActivationManager.iss into release-installer\\TateDeveloperActivationManager-Setup-1.0.0-win-x64.exe."
        command={`& "C:\\Program Files (x86)\\Inno Setup 6\\ISCC.exe" installer\\TateActivationManager.iss`}
      />
    </div>
  );
}
