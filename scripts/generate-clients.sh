#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SPEC="$ROOT/backend/openapi/v1.json"
FRONTEND="$ROOT/frontend"
FRONTEND_OUT="$FRONTEND/src/app/api"
CORE="$ROOT/mobile/packages/mibus_core"
CORE_OUT="$CORE/lib/api"

REQUIRE_ALL=false
for arg in "$@"; do
  case "$arg" in
    --require-all) REQUIRE_ALL=true ;;
    -h|--help)
      echo "Uso: scripts/generate-clients.sh [--require-all]"
      echo "  Regenera backend/openapi/v1.json y los clientes de Angular y Dart."
      echo "  --require-all  falla si falta la configuración de algún generador (para CI)."
      exit 0
      ;;
    *) echo "Opción desconocida: $arg" >&2; exit 64 ;;
  esac
done

step() { printf '\n==> %s\n' "$*"; }
warn() { printf 'AVISO: %s\n' "$*" >&2; }

replace_preserving_readme() {
  local source="$1" target="$2"
  mkdir -p "$target"
  cp -R "$source"/. "$target"/
  local relative
  while IFS= read -r -d '' file; do
    relative="${file#"$target"/}"
    [[ "$relative" == README.md || -e "$source/$relative" ]] || rm -f "$file"
  done < <(find "$target" -type f -print0)
  find "$target" -mindepth 1 -type d -empty -delete
}

frontend_ready() {
  [[ -f "$FRONTEND/package.json" ]] && grep -q '"ng-openapi-gen"' "$FRONTEND/package.json" \
    && [[ -e "$FRONTEND/node_modules/.bin/ng-openapi-gen" || -e "$FRONTEND/node_modules/.bin/ng-openapi-gen.cmd" ]]
}

dart_ready() {
  [[ -f "$CORE/pubspec.yaml" ]] && grep -q 'swagger_parser' "$CORE/pubspec.yaml" && [[ -f "$CORE/swagger_parser.yaml" ]]
}

missing=()
frontend_ready || missing+=("Angular: falta ng-openapi-gen en frontend/package.json (devDependency) o no se ejecutó 'npm ci' en frontend/.")
dart_ready || missing+=("Dart: falta swagger_parser en mobile/packages/mibus_core/pubspec.yaml o el archivo mobile/packages/mibus_core/swagger_parser.yaml.")

if [[ ${#missing[@]} -gt 0 && "$REQUIRE_ALL" == true ]]; then
  for message in "${missing[@]}"; do warn "$message"; done
  echo "No se generó nada porque se pidió --require-all." >&2
  exit 1
fi

step "Compilando MiBus.Api para regenerar backend/openapi/v1.json"
dotnet build "$ROOT/backend/src/MiBus.Api" --nologo -v quiet
[[ -s "$SPEC" ]] || { echo "No se generó $SPEC." >&2; exit 1; }

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

if frontend_ready; then
  step "Generando el cliente TypeScript (ng-openapi-gen)"
  config_args=()
  [[ -f "$FRONTEND/ng-openapi-gen.json" ]] && config_args=(--config "$FRONTEND/ng-openapi-gen.json")
  (cd "$FRONTEND" && npx --no-install ng-openapi-gen "${config_args[@]}" --input "$SPEC" --output "$WORK/ts")
  replace_preserving_readme "$WORK/ts" "$FRONTEND_OUT"
  echo "Cliente Angular actualizado en frontend/src/app/api/."
fi

if dart_ready; then
  step "Generando el cliente Dart (swagger_parser)"
  readme_backup="$WORK/README.dart.md"
  [[ -f "$CORE_OUT/README.md" ]] && cp "$CORE_OUT/README.md" "$readme_backup"
  mkdir -p "$CORE_OUT"
  find "$CORE_OUT" -mindepth 1 -maxdepth 1 ! -name README.md -exec rm -rf {} +
  (cd "$CORE" && dart run swagger_parser)
  [[ -f "$readme_backup" ]] && cp "$readme_backup" "$CORE_OUT/README.md"
  (cd "$CORE" && dart run build_runner build)
  dart format "$CORE_OUT"
  echo "Cliente Dart actualizado en mobile/packages/mibus_core/lib/api/."
fi

if [[ ${#missing[@]} -gt 0 ]]; then
  printf '\n'
  for message in "${missing[@]}"; do warn "$message (se omitió ese cliente)"; done
fi

step "Listo"
