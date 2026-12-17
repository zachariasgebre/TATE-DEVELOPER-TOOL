export interface SolutionFileEntry {
  path: string;
  name: string;
  category: 'Core & Crypto' | 'SQLite & Migrations' | 'WPF Desktop UI' | 'Unit Tests' | 'Build & Installer';
  language: string;
  content: string;
}

const rawModules = import.meta.glob('/windows-solution/**/*', {
  query: '?raw',
  import: 'default',
  eager: true,
}) as Record<string, string>;

function classifyCategory(relPath: string): SolutionFileEntry['category'] {
  if (relPath.startsWith('tests/')) return 'Unit Tests';
  if (relPath.includes('/Data/')) return 'SQLite & Migrations';
  if (relPath.startsWith('src/TateActivationManager.Core/')) return 'Core & Crypto';
  if (relPath.startsWith('src/TateActivationManager.App/')) return 'WPF Desktop UI';
  return 'Build & Installer';
}

function detectLanguage(relPath: string): string {
  if (relPath.endsWith('.cs')) return 'csharp';
  if (relPath.endsWith('.xaml')) return 'xml';
  if (relPath.endsWith('.sql')) return 'sql';
  if (relPath.endsWith('.csproj') || relPath.endsWith('.sln')) return 'xml';
  if (relPath.endsWith('.iss')) return 'ini';
  if (relPath.endsWith('.md')) return 'markdown';
  return 'text';
}

export const SOLUTION_FILES: SolutionFileEntry[] = Object.entries(rawModules)
  .map(([fullPath, content]) => {
    const relPath = fullPath.replace(/^\/windows-solution\//, '');
    const parts = relPath.split('/');
    return {
      path: relPath,
      name: parts[parts.length - 1],
      category: classifyCategory(relPath),
      language: detectLanguage(relPath),
      content,
    };
  })
  .sort((a, b) => a.path.localeCompare(b.path));
