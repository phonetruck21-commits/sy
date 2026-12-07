#!/bin/bash
cd "$(dirname "$0")"
echo
echo "  ===================================="
echo "   PhoneTruck - הרצת שטח"
echo "  ===================================="
echo
if ! command -v claude >/dev/null 2>&1; then
  echo "  [!] Claude Code לא מותקן. פתח את README.md להתקנה חד-פעמית."
  echo
  read -r -p "הקש Enter לסגירה..."
  exit 1
fi
echo "  Claude Code ייפתח ויתחיל את הסבב. אפשר גם להקליד /field"
echo
claude "התחל הרצת שטח עכשיו לפי ההוראות ב-CLAUDE.md ובפקודה field"
