#!/usr/bin/env bash
# Bricht ab, wenn der App-Code eine Adresse enthält, die nicht erlaubt ist.
# Offthekeys darf nur mit Groq und sejerlaenner.tech (Update-Check) sprechen.
set -euo pipefail
cd "$(dirname "$0")/.."
ALLOWED="api.groq.com sejerlaenner.tech schemas.microsoft.com schemas.lepo.co"   # schemas.*: XAML-Namensräume, keine Netzadressen
PENDING="${PENDING_HOSTS-}"
hosts=$(find src -type f \( -name '*.cs' -o -name '*.xaml' \) -not -path '*/obj/*' -not -path '*/bin/*' -not -name 'SelfTest*' \
        -exec grep -ohE 'https?://[A-Za-z0-9.-]+' {} + | sed -E 's#https?://##' | sort -u)
bad=""
for h in $hosts; do
  case " $ALLOWED $PENDING " in *" $h "*) ;; *) bad="$bad $h";; esac
done
echo "Hosts im Code: $(echo $hosts)"
if [ -n "$bad" ]; then echo "NICHT ERLAUBT:$bad"; exit 1; fi
echo "Hosts ok"
