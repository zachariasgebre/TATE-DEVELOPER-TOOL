import { useMemo, useState } from 'react';
import { Check, Copy, Search } from 'lucide-react';
import { SOLUTION_FILES, SolutionFileEntry } from '../data/solutionFiles';

const CATEGORIES: Array<'All' | SolutionFileEntry['category']> = [
  'All',
  'Core & Crypto',
  'SQLite & Migrations',
  'WPF Desktop UI',
  'Unit Tests',
  'Build & Installer',
];

export function SolutionExplorer() {
  const [selectedCategory, setSelectedCategory] = useState<'All' | SolutionFileEntry['category']>('All');
  const [searchQuery, setSearchQuery] = useState('');
  const [selectedPath, setSelectedPath] = useState<string>(
    SOLUTION_FILES.find((f) => f.path.endsWith('Ed25519SigningService.cs'))?.path ?? SOLUTION_FILES[0]?.path ?? ''
  );
  const [copiedPath, setCopiedPath] = useState<string | null>(null);

  const filteredFiles = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    return SOLUTION_FILES.filter((file) => {
      if (selectedCategory !== 'All' && file.category !== selectedCategory) return false;
      if (!q) return true;
      return file.path.toLowerCase().includes(q) || file.content.toLowerCase().includes(q);
    });
  }, [selectedCategory, searchQuery]);

  const activeFile = useMemo(
    () => SOLUTION_FILES.find((f) => f.path === selectedPath) ?? filteredFiles[0] ?? null,
    [selectedPath, filteredFiles]
  );

  const handleCopyFile = async () => {
    if (!activeFile) return;
    await navigator.clipboard.writeText(activeFile.content);
    setCopiedPath(activeFile.path);
    window.setTimeout(() => setCopiedPath(null), 1800);
  };

  const lineCount = activeFile ? activeFile.content.split('\n').length : 0;

  return (
    <div className="space-y-5">
      <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
        <div className="flex flex-wrap items-center gap-1 bg-slate-100 p-1 rounded-lg">
          {CATEGORIES.map((category) => (
            <button
              key={category}
              type="button"
              onClick={() => setSelectedCategory(category)}
              className={`px-3 py-1.5 text-xs font-medium rounded-md transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
                selectedCategory === category
                  ? 'bg-white text-slate-900 shadow-xs'
                  : 'text-slate-600 hover:text-slate-900'
              }`}
            >
              {category}
            </button>
          ))}
        </div>

        <div className="relative w-full lg:w-72">
          <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="text"
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
            placeholder="Filter files or symbols..."
            className="w-full pl-9 pr-3 py-2 text-sm bg-white border border-slate-200 rounded-md focus:outline-none focus:ring-2 focus:ring-blue-600"
          />
        </div>
      </div>

      <div className="grid grid-cols-1 lg:grid-cols-12 border border-slate-200 rounded-lg bg-white overflow-hidden min-h-[640px]">
        {/* File Tree */}
        <div className="lg:col-span-4 border-b lg:border-b-0 lg:border-r border-slate-200 flex flex-col">
          <div className="px-4 py-3 border-b border-slate-200 flex items-center justify-between text-xs text-slate-500">
            <span className="font-medium text-slate-700">Solution Files</span>
            <span className="tabular-nums">{filteredFiles.length} files</span>
          </div>

          <div className="divide-y divide-slate-100 overflow-y-auto max-h-[620px]">
            {filteredFiles.length === 0 ? (
              <div className="p-6 text-center text-sm text-slate-500">
                No solution files match your current filter.
              </div>
            ) : (
              filteredFiles.map((file) => {
                const isSelected = activeFile?.path === file.path;
                return (
                  <button
                    key={file.path}
                    type="button"
                    onClick={() => setSelectedPath(file.path)}
                    className={`w-full text-left px-4 py-2.5 transition-colors cursor-pointer ${
                      isSelected ? 'bg-blue-50 text-blue-900' : 'hover:bg-slate-50 text-slate-700'
                    }`}
                  >
                    <div className="text-sm font-medium truncate">{file.name}</div>
                    <div className="text-xs text-slate-500 truncate mt-0.5 font-mono">{file.path}</div>
                  </button>
                );
              })
            )}
          </div>
        </div>

        {/* Source Code Viewer */}
        <div className="lg:col-span-8 flex flex-col bg-white">
          {activeFile ? (
            <>
              <div className="px-5 py-3 border-b border-slate-200 flex items-center justify-between gap-4">
                <div className="min-w-0">
                  <div className="text-sm font-semibold text-slate-900 font-mono truncate">{activeFile.path}</div>
                  <div className="flex items-center gap-2 text-xs text-slate-500 mt-0.5 tabular-nums">
                    <span>{activeFile.category}</span>
                    <span aria-hidden="true">·</span>
                    <span>{lineCount} lines</span>
                    <span aria-hidden="true">·</span>
                    <span>{activeFile.content.length.toLocaleString()} chars</span>
                  </div>
                </div>

                <button
                  type="button"
                  onClick={handleCopyFile}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-slate-700 bg-white border border-slate-200 rounded-md hover:bg-slate-50 transition-colors whitespace-nowrap shrink-0 cursor-pointer"
                >
                  {copiedPath === activeFile.path ? (
                    <>
                      <Check className="w-3.5 h-3.5 text-emerald-600" />
                      <span>Copied</span>
                    </>
                  ) : (
                    <>
                      <Copy className="w-3.5 h-3.5 text-slate-500" />
                      <span>Copy File</span>
                    </>
                  )}
                </button>
              </div>

              <div className="overflow-auto max-h-[620px] bg-slate-950 text-slate-100 p-4 text-xs leading-relaxed font-mono flex-1">
                <pre className="m-0 whitespace-pre">{activeFile.content}</pre>
              </div>
            </>
          ) : (
            <div className="p-8 text-sm text-slate-500">Select a file from the left tree to inspect its source code.</div>
          )}
        </div>
      </div>
    </div>
  );
}
