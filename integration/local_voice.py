"""Isolated child process. Resolve only the project's fixed phrase and voice modules."""
from pathlib import Path
import sys


if __name__ == "__main__":
    if sys.argv[1:] != ["--pipe"] or not sys.flags.isolated or not sys.flags.no_site:
        raise SystemExit(2)
    sys.path.append(str(Path(__file__).resolve().parents[1]))
    from conversation.japanese_tts import main
    raise SystemExit(main())
