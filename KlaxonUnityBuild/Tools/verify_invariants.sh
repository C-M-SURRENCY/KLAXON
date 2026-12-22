#!/usr/bin/env bash
set -euo pipefail

# KLAXON invariant verification script (INV-01 .. INV-10)
# Usage: ./Tools/verify_invariants.sh

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
cd "$PROJECT_ROOT"

FAILURES=0

pass() { printf "[PASS] %s\n" "$1"; }
fail() { printf "[FAIL] %s\n" "$1"; FAILURES=$((FAILURES + 1)); }

# INV-01: Zero references to prior working title anywhere in Assets/ or ProjectSettings/
if grep -rniE "object-4|object4" Assets/ ProjectSettings/ 2>/dev/null; then
  fail "INV-01: Deprecated working title reference found in Assets/ or ProjectSettings/"
else
  pass "INV-01: Zero deprecated working title references"
fi

# INV-02: Unity 6000.7.x (6.7 LTS) pinned
if [ -f "ProjectSettings/ProjectVersion.txt" ] && grep -qE "^m_EditorVersion: 6000\.7\." ProjectSettings/ProjectVersion.txt; then
  pass "INV-02: Unity 6000.7.x LTS engine pin verified"
else
  fail "INV-02: ProjectSettings/ProjectVersion.txt does not match 6000.7.x"
fi

# INV-03: URP only (no HDRP), native renderScale = 1.0
if grep -q '"com.unity.render-pipelines.universal"' Packages/manifest.json && \
   ! grep -q '"com.unity.render-pipelines.high-definition"' Packages/manifest.json; then
  pass "INV-03a: URP present and HDRP absent in Packages/manifest.json"
else
  fail "INV-03a: Render pipeline constraint violated in Packages/manifest.json"
fi

if [ -f "Assets/Settings/PC_RPAsset.asset" ] && grep -qE "^[[:space:]]*m_RenderScale:[[:space:]]*1(\.0+)?$" Assets/Settings/PC_RPAsset.asset; then
  pass "INV-03b: PC_RPAsset renderScale = 1.0 (native)"
else
  fail "INV-03b: PC_RPAsset renderScale is not 1.0"
fi

# INV-04: UI Toolkit only (zero uGUI Canvas / TextMeshPro in runtime scenes/prefabs/scripts)
UGUI_HITS=0
if [ -d "Assets/_Project" ]; then
  if grep -rnE "UnityEngine\.UI\.Canvas|m_Script:.*guid: dc42784cf147c0c48a680349fa168899|using UnityEngine\.UI;|using TMPro;" Assets/_Project/ 2>/dev/null; then
    UGUI_HITS=1
  fi
fi
if [ "$UGUI_HITS" -eq 0 ]; then
  pass "INV-04: Zero uGUI / TextMeshPro references in Assets/_Project/"
else
  fail "INV-04: uGUI / TextMeshPro reference detected in Assets/_Project/"
fi

# INV-05: New Input System only (activeInputHandler == 1 and zero UnityEngine.Input. calls)
if grep -qE "^[[:space:]]*activeInputHandler:[[:space:]]*1$" ProjectSettings/ProjectSettings.asset; then
  pass "INV-05a: Active Input Handling set to Input System Package (New)"
else
  fail "INV-05a: activeInputHandler is not 1 (New Input System only)"
fi

if [ -d "Assets/_Project/Scripts" ] && grep -rnE "UnityEngine\.Input\." Assets/_Project/Scripts/ 2>/dev/null; then
  fail "INV-05b: Legacy UnityEngine.Input. call found in Assets/_Project/Scripts/"
else
  pass "INV-05b: Zero legacy UnityEngine.Input. calls"
fi

# INV-06: No legacy FishNet [SyncVar] attribute syntax (must use SyncVar<T> class fields)
if [ -d "Assets/_Project/Scripts" ] && grep -rnE "\[SyncVar(\(|\]|\s)" Assets/_Project/Scripts/ 2>/dev/null; then
  fail "INV-06: Legacy [SyncVar] attribute found (use SyncVar<T> field)"
else
  pass "INV-06: Zero legacy [SyncVar] attributes"
fi

# INV-08: ASSET_MANIFEST.json present for Valve Jan 2026 AI disclosure tracking
if [ -f "ASSET_MANIFEST.json" ]; then
  pass "INV-08: ASSET_MANIFEST.json present"
else
  fail "INV-08: ASSET_MANIFEST.json missing"
fi

# INV-10: ENABLE_FULL_ROSTER must NOT be enabled in ProjectSettings scriptingDefineSymbols
if grep -q "ENABLE_FULL_ROSTER" ProjectSettings/ProjectSettings.asset 2>/dev/null; then
  fail "INV-10: ENABLE_FULL_ROSTER is defined in ProjectSettings.asset (must stay OFF for demo)"
else
  pass "INV-10: ENABLE_FULL_ROSTER is OFF in ProjectSettings"
fi

# Check physics fixed timestep (INV-12 baseline)
if grep -qE "^[[:space:]]*Fixed Timestep:[[:space:]]*0\.02$" ProjectSettings/TimeManager.asset; then
  pass "INV-12: Fixed Timestep = 0.02s (50 Hz physics)"
else
  fail "INV-12: Fixed Timestep is not 0.02s"
fi

if [ "$FAILURES" -ne 0 ]; then
  printf "\nVerification FAILED with %d failure(s).\n" "$FAILURES"
  exit 1
fi

printf "\nAll checked KLAXON invariants PASSED.\n"
exit 0
