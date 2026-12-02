#!/usr/bin/env python3
"""Druckt die C#-Zeilen für DictatePrompts.PunctuationByLanguage aus Dictates DictatePromptDefaults.kt.

Aufruf: scripts/gen-dictate-prompts.py <pfad/zu/DictatePromptDefaults.kt>
Die Ausgabe ersetzt die Einträge zwischen `{` und `};` in src/Voica/Core/DictatePrompts.cs.
Quelle holen: gh api "repos/DevEmperor/DictateKeyboard/contents/lib/dictate-core/src/main/kotlin/dev/patrickgold/
florisboard/dictate/data/prompts/DictatePromptDefaults.kt?ref=vX.Y.Z" --jq .content | base64 -d > DictatePromptDefaults.kt
"""
import json, re, sys

src = open(sys.argv[1], encoding="utf-8").read()
const = re.search(r'const val PUNCTUATION_CAPITALIZATION = "([^"]*)"', src).group(1)
body = src[src.index("PUNCTUATION_BY_LANGUAGE: Map<String, String> = mapOf("):]
body = body[: body.index("\n    )")]
entries = []
for line in body.splitlines():
    m = re.match(r'\s*"([a-z-]+)" to (PUNCTUATION_CAPITALIZATION|"((?:[^"\\]|\\.)*)"),\s*$', line)
    if m:
        entries.append((m.group(1), const if m.group(2) == "PUNCTUATION_CAPITALIZATION" else m.group(3)))
for k, v in entries:
    print(f'        ["{k}"] = {json.dumps(v, ensure_ascii=False)},')
print(f"// {len(entries)} Einträge", file=sys.stderr)
