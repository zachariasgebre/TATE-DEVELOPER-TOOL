import { useState } from 'react';
import { Code2, Download, FileText, ShieldCheck } from 'lucide-react';
import { SOLUTION_FILES } from './data/solutionFiles';
import { buildZipBlob } from './utils/zipArchive';
import { SolutionExplorer } from './components/SolutionExplorer';
import { OfflineTokenWorkbench } from './components/OfflineTokenWorkbench';
import { ArchitectureAndBuildView } from './components/ArchitectureAndBuildView';

type ActiveSection = 'explorer' | 'workbench' | 'build';

export default function App() {
  const [activeSection, setActiveSection] = useState<ActiveSection>('explorer');

  const handleDownloadZip = () => {
    const blob = buildZipBlob(
      SOLUTION_FILES.map((file) => ({
        path: `TateDeveloperActivationManager/${file.path}`,
        content: file.content,
      }))
    );
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = 'tate-developer-activation-manager-dotnet10.zip';
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  };

  const sectionLabel =
    activeSection === 'explorer'
      ? 'Windows .NET 10 WPF Source Explorer'
      : activeSection === 'workbench'
        ? 'Ed25519 Offline Token Workbench'
        : 'Windows Build & Release Guide';

  return (
    <div className="min-h-screen flex flex-col lg:flex-row bg-slate-50 text-slate-900">
      {/* Sidebar */}
      <aside className="w-full lg:w-64 bg-slate-900 text-slate-100 flex flex-col justify-between shrink-0 p-5">
        <div className="space-y-6">
          <div>
            <div className="text-base font-bold tracking-tight font-display text-white">
              TATE Activation Manager
            </div>
            <div className="text-xs text-slate-400 mt-1">
              .NET 10 · WPF · SQLite · Ed25519
            </div>
          </div>

          <nav className="space-y-1">
            <button
              type="button"
              onClick={() => setActiveSection('explorer')}
              className={`w-full flex items-center gap-2.5 px-3 py-2 text-sm font-medium rounded-md transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
                activeSection === 'explorer'
                  ? 'bg-slate-800 text-white'
                  : 'text-slate-300 hover:bg-slate-800/60 hover:text-white'
              }`}
            >
              <Code2 className="w-4 h-4 shrink-0" />
              <span>C# &amp; WPF Source</span>
            </button>

            <button
              type="button"
              onClick={() => setActiveSection('workbench')}
              className={`w-full flex items-center gap-2.5 px-3 py-2 text-sm font-medium rounded-md transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
                activeSection === 'workbench'
                  ? 'bg-slate-800 text-white'
                  : 'text-slate-300 hover:bg-slate-800/60 hover:text-white'
              }`}
            >
              <ShieldCheck className="w-4 h-4 shrink-0" />
              <span>Ed25519 Workbench</span>
            </button>

            <button
              type="button"
              onClick={() => setActiveSection('build')}
              className={`w-full flex items-center gap-2.5 px-3 py-2 text-sm font-medium rounded-md transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
                activeSection === 'build'
                  ? 'bg-slate-800 text-white'
                  : 'text-slate-300 hover:bg-slate-800/60 hover:text-white'
              }`}
            >
              <FileText className="w-4 h-4 shrink-0" />
              <span>Build &amp; Release</span>
            </button>
          </nav>
        </div>

        <div className="mt-6 pt-5 border-t border-slate-800 text-xs text-slate-400 space-y-1 tabular-nums">
          <div>Solution files: {SOLUTION_FILES.length}</div>
          <div>Target: net10.0-windows</div>
          <div>Offline-only architecture</div>
        </div>
      </aside>

      {/* Main Content */}
      <div className="flex-1 flex flex-col min-w-0">
        <header className="bg-white border-b border-slate-200 px-6 py-4 flex items-center justify-between gap-4">
          <div className="min-w-0">
            <h1 className="text-lg font-semibold text-slate-900 truncate font-display">
              {sectionLabel}
            </h1>
          </div>

          <button
            type="button"
            onClick={handleDownloadZip}
            className="inline-flex items-center gap-2 px-4 py-2 text-xs font-semibold text-white bg-blue-700 hover:bg-blue-800 rounded-md transition-colors whitespace-nowrap shrink-0 cursor-pointer"
          >
            <Download className="w-4 h-4 shrink-0" />
            <span>Download .NET 10 Solution (.zip)</span>
          </button>
        </header>

        <main className="flex-1 p-6 max-w-[1320px] w-full">
          {activeSection === 'explorer' && <SolutionExplorer />}
          {activeSection === 'workbench' && <OfflineTokenWorkbench />}
          {activeSection === 'build' && <ArchitectureAndBuildView />}
        </main>
      </div>
    </div>
  );
}
