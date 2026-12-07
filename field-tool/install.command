#!/bin/bash
cd "$(dirname "$0")"
echo
echo "  ======================================"
echo "   PhoneTruck - התקנה חד-פעמית"
echo "  ======================================"
echo
if ! command -v brew >/dev/null 2>&1; then
  echo "  מתקין Homebrew..."
  /bin/bash -c "$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)"
  eval "$(/opt/homebrew/bin/brew shellenv 2>/dev/null)"
fi
echo "  [1/4] Node.js..."; brew install node
echo "  [2/4] ADB..."; brew install --cask android-platform-tools
echo "  [3/4] nmap..."; brew install nmap
echo "  [4/4] Claude Code..."; npm install -g @anthropic-ai/claude-code
echo
echo "  ההתקנה הסתיימה! עכשיו לחיצה כפולה על field-run."
echo "  בפעם הראשונה מתחברים עם חשבון Claude."
echo
read -r -p "הקש Enter לסגירה..."
