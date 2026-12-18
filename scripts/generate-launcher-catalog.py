"""Extract English copy explicitly marked for Apple Translation."""
import re
import sys
from pathlib import Path

strings = set()
for name in sys.argv[1:]:
    source = Path(name).read_text()
    strings.update(re.findall(r'\blauncherText\(("(?:\\[^\n]|[^"\\\n])*")\)', source))
    strings.update(re.findall(r'\blauncherText\(("(?:\\[^\n]|[^"\\\n])*"),', source))
    if name.endswith(".cs"):
        settings = source.partition("private IEnumerable<PocketSetting> ReadSettings")[2].partition("private void SaveSetting")[0]
        for line in settings.splitlines():
            if "yield return Mode(" in line:
                literals = re.findall(r'"(?:\\[^\n]|[^"\\\n])*"', line)
                strings.update(literals[1:2] + literals[3:])
        continue
    for line in source.splitlines():
        if "// Launcher translation keys" in line:
            strings.update(re.findall(r'"(?:\\[^\n]|[^"\\\n])*"', line.split("//")[0]))
print("let pocketLauncherEnglish: [String] = [")
strings.discard('""')
for string in sorted(strings):
    print(f"    {string},")
print("]")
