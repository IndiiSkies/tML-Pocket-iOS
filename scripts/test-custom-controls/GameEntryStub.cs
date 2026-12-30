namespace RotatingArtLauncher;

// Minimal test-only stand-in for GameLibrary.GameEntry. InputProfile only needs
// AssemblyPath; the production record also carries the game's display title.
internal sealed record GameEntry(string Title, string AssemblyPath);
