#!/bin/bash
# פרסום גרסה למאגר העדכונים הציבורי (רק ה-zip וקובץ latest.json, בלי קוד).
# שימוש: tools/publish-update.sh <גרסה> <נתיב ל-zip> "<מה חדש>" [תיקיית המאגר הציבורי]
set -e
V="$1"; ZIP="$2"; NOTES="$3"; DIR="${4:-/home/user/gadgets-updates}"
REPO="MOSHE-MIZRAHI/gadgets-updates"
NAME="GadgetsPlatform-v$V-win-x64.zip"
mkdir -p "$DIR/files"
cp "$ZIP" "$DIR/files/$NAME"
python3 - "$DIR/latest.json" "$V" "$NOTES" "https://raw.githubusercontent.com/$REPO/main/files/$NAME" <<'PY'
import json,sys
p,v,n,u=sys.argv[1:]
json.dump({"version":v,"notes":n,"url":u},open(p,"w",encoding="utf-8"),ensure_ascii=False,indent=2)
PY
cd "$DIR"
git add -A
git commit -q -m "גרסה $V"
git -c push.negotiate=true push -q origin main
echo "PUBLISHED $V"
