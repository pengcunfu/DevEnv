# ============================================================
#  DevEnv - build / release entry point
#  Run `make` (or `make help`) for the target list.
#
#  KEEP THIS FILE PURE ASCII. GNU Make on Windows transcodes
#  non-ASCII text read from the makefile, so UTF-8 comments and
#  strings come out as mojibake in `make help`.
#  Check: LC_ALL=C grep -c '[^ -~	]' Makefile    # must be 0
# ============================================================

# --- Windows shell bootstrap (do not remove) -----------------------------
# Git for Windows ships sh.exe / rm.exe / mkdir.exe in <Git>\usr\bin, but only
# <Git>\cmd (git.exe only) is on PATH by default. With no sh.exe on PATH, GNU
# Make silently falls back to cmd.exe: recipes needing a POSIX shell break and
# `echo "x"` prints the quotes literally.
# Locate <Git>\usr\bin with make builtins only - a $(shell ...) probe would
# emit errors on the shells where it does not apply, and `2>NUL` under sh
# leaves a stray file named NUL. No-op on Linux/macOS and where sh is on PATH.
#
# Load-bearing here: clean/installer/docs use rm, `[ -d ]`, command -v, `$$()`.
ifeq ($(OS),Windows_NT)
  sp       := $(subst ,, )
  GIT_ROOT := $(patsubst %/cmd,%,$(firstword $(filter %/cmd,$(subst ;, ,$(subst \,/,$(PATH))))))
  ifeq ($(wildcard $(GIT_ROOT)/usr/bin/sh.exe),)
    GIT_ROOT := $(firstword $(foreach d,C:/Program$(sp)Files/Git C:/Program$(sp)Files$(sp)(x86)/Git,\
                  $(if $(wildcard $(d)/usr/bin/sh.exe),$(d))))
  endif
  ifneq ($(GIT_ROOT),)
    PATH_SEP := $(if $(findstring ;,$(PATH)),;,:)
    SHELL    := $(GIT_ROOT)/usr/bin/sh.exe
    export PATH := $(GIT_ROOT)/usr/bin$(PATH_SEP)$(PATH)
  endif
endif

# ============================================================
#  CONFIG - keep in sync with .github/workflows/release.yml
# ============================================================
APP_ID      := DevEnv
CSPROJ      := DevEnv/DevEnv.csproj
RUNTIME     := win-x64

PUBLISH_DIR := publish/$(RUNTIME)
RELEASE_DIR := publish/release

# Version of record: the VERSION file at the repo root (csproj/CHANGELOG must
# match it - see `make verify`). $(file ...) reads it without spawning a shell.
VER := $(strip $(file <VERSION))

# PowerShell host for the .ps1 helpers: PS7 when installed, else Windows
# PowerShell 5.1. Override with `make <target> PS=pwsh`.
PS ?= $(if $(wildcard C:/Program$(sp)Files/PowerShell/7/pwsh.exe),pwsh,powershell)

# Overridable knobs (never set as environment variables by these recipes).
# Release is the default for build, test and publish - what ships is what you
# test. `run` is deliberately pinned to Debug; any previous instance of the
# same configuration is closed by stop-app before either target builds, so
# Debug and Release builds never lock or kill each other.
# Day-to-day: edit code, then `make run` - it serves webui from the Vite dev
# server (npm run dev, HMR, no webui build), compiles Debug incrementally and
# launches. Use `make build` / `make test` for the release compile check and
# the xunit suite.
CONFIG ?= Release
ARGS   ?=
BUMP_ARGS    ?=
UPGRADE_ARGS ?=

# ============================================================
.DEFAULT_GOAL := help

.PHONY: help build run test publish package upgrade bump-version verify release web deploy-web clean stop-app webui

help:
	@echo "DevEnv - available commands"
	@echo "$(if $(VER),  current version: $(VER),[warn] VERSION file missing)"
	@echo ""
	@echo "  make build        Build webui then DevEnv.sln ($(CONFIG))"
	@echo "  make run          Run the WPF host (Debug) against the Vite dev server (npm run dev)"
	@echo "  make webui        Build the Vue single-page shell (webui/dist)"
	@echo "  make test         Run the xunit suite (DevEnv.Tests)"
	@echo "  make publish      Build NSIS setup -> $(RELEASE_DIR)/"
	@echo "  make package      Build NSIS setup -> $(RELEASE_DIR)/"
	@echo "  make upgrade      Bump patch version (no CHANGELOG), package, then silently install the NSIS setup"
	@echo "  make bump-version Bump version only (VERSION + csproj + CHANGELOG)"
	@echo "  make verify       Check VERSION / DevEnv.csproj / CHANGELOG agree"
	@echo "  make release      verify, then tag v<VER> and push (starts the CI release)"
	@echo "  make web          Vite dev server for website/ (npm install on first run)"
	@echo "  make deploy-web   Build and deploy website/ to Cloudflare Pages"
	@echo "  make clean        Remove project bin/ obj/, legacy root output and publish artifacts"
	@echo ""
	@echo "  make package ARGS=-AllAssets   also emit portable zip, component zips and manifests (CI set)"
	@echo "  make upgrade UPGRADE_ARGS=-DryRun    show what upgrade would do (version not bumped)"
	@echo "  make upgrade BUMP_ARGS=\"-Part minor\"   choose version bump (default: patch)"
	@echo "  make bump-version BUMP_ARGS=\"-Note \\\"...\\\"\"   changelog bullet when unreleased is empty"
	@echo "  CONFIG overrides the build configuration (default: Release)"

# ------------------------------------------------------------
#  Targets that earn their keep: multi-step pipelines, long flag sets, fixed
#  artifact paths, a fixed project path. `build` is here because the solution
#  path plus the config knob are the one command everyone types; `restore`
#  and `format` stay out - they save zero keystrokes.
# ------------------------------------------------------------

# Close a running host instance before touching its output. The WPF process
# keeps bin/Debug or bin/Release open, and dotnet build then fails with
# MSB3027 / MSB3021 until it exits. Called by build and run; safe to run alone.
# Only instances from the same configuration's output are closed (run is
# Debug, build is $(CONFIG)), so the two can run side by side. Alone it stops
# every instance. The script reads the assembly name from the csproj, so this
# file stays ASCII.
STOP_CONFIG ?=

stop-app:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/stop-app.ps1 $(if $(STOP_CONFIG),-Configuration $(STOP_CONFIG))

# Vue single-page shell (webui/). The host embeds webui/dist as an EmbeddedResource,
# so build it before dotnet build. First run installs npm packages.
webui:
	@cd webui && { [ -d node_modules ] || npm install --no-audit --no-fund; } && npm run build

# Whole solution: host + core + tests. Same entry point CI uses before packing.
build: STOP_CONFIG := $(CONFIG)
build: webui stop-app
	@dotnet build DevEnv.sln -c $(CONFIG) --nologo

# WPF host (Vue shell with one WebView2; translator keeps a second WebView2).
# The SPA is served by the Vite dev server (`npm run dev` in webui/, HMR), not
# by a per-launch webui build: scripts/run-dev.ps1 starts (or reuses) the dev
# server, points the host at it with DEVENV_WEBUI_URL and runs `dotnet run`
# (incremental Debug build). The script also sets DEVENV_DEV=1 (development
# mode: the host skips the single-instance mutex so it can run beside an
# installed release). Pinned to Debug: Release is reserved for `make build` /
# `make test` / packaging. Only a previous Debug instance is stopped first, so
# a running Release build is left untouched and Debug never locks bin/Release.
run: STOP_CONFIG := Debug
run: stop-app
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/run-dev.ps1

# Unit tests for the service layer. Kept as its own project (not a `dotnet test`
# over the whole solution) so the WPF host never has to be launched for a
# service-layer change.
test:
	@dotnet test DevEnv.Tests/DevEnv.Tests.csproj -c $(CONFIG) --nologo

# scripts/publish.ps1 delegates to package-release.ps1 and keeps only the NSIS
# setup exe in $(RELEASE_DIR); intermediate publish folders live in %TEMP%.
publish: webui
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/publish.ps1 $(ARGS)
	@echo "[ok] installer -> $(RELEASE_DIR)"

# NSIS installer only by default. CI passes -AllAssets for the portable zip,
# component zips, latest.json and components.json. The same script is called by
# .github/workflows/release.yml; keep the two in sync. NSIS 3.x is required
# (pass NSIS_DIR or -NsisDir if needed).
package: webui
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -OutputDir $(RELEASE_DIR) $(ARGS)
	@echo "[ok] installer -> $(RELEASE_DIR)"

# Bump VERSION / csproj / CHANGELOG only.
bump-version:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/bump-version.ps1 $(BUMP_ARGS)

# Bump the patch version (unless UPGRADE_ARGS contains -DryRun), package the
# release (NSIS setup), then silently install
# the setup (/S) and start the new version. Rolls back the old exe on failure.
upgrade:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/bump-version.ps1 -SkipChangelog $(BUMP_ARGS) $(if $(findstring DryRun,$(UPGRADE_ARGS)),-DryRun,)
	@$(MAKE) package
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/upgrade.ps1 -ReleaseDir "$(RELEASE_DIR)" $(UPGRADE_ARGS)

# Three files must agree before a tag is cut; the CI workflow re-checks the
# same thing and fails the release if they drift.
verify:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File scripts/verify-version.ps1 $(ARGS)

# Outward-facing and hard to undo: pushes the tag that triggers release.yml.
# Refuses a dirty tree (an uncommitted version bump would tag the wrong
# commit) and refuses to reuse an existing tag.
release: verify
	@git diff --quiet && git diff --cached --quiet || { echo "[error] working tree is dirty - commit the version bump first"; exit 1; }
	@git rev-parse -q --verify "refs/tags/v$(VER)" >/dev/null && { echo "[error] tag v$(VER) already exists"; exit 1; } || true
	@git tag -a "v$(VER)" -m "$(APP_ID) v$(VER)"
	@echo "[ok] tagged v$(VER)"
	@git push origin "v$(VER)"
	@echo "[ok] pushed v$(VER) - GitHub Actions is now building the release"

# Two steps: first-run dependency install, then the dev server.
# No URL is echoed on purpose - the port shifts when 5173 is taken, so Vite's
# own banner is the only reliable place to read it from.
web:
	@[ -d website/node_modules ] || { echo "web deps missing - running npm install (first run only)"; cd website && npm install; }
	@echo "[ok] starting vite dev server"
	@cd website && npm run dev

# Docs ship from this machine, not CI: one manual step. The script handles
# npm install, build and wrangler deploy (browser login on first run).
deploy-web:
	@$(PS) -NoProfile -ExecutionPolicy Bypass -File website/deploy.ps1 $(ARGS)

# Only removes what this makefile produces, and only gitignored paths.
# publish/ is left alone apart from the two generated subdirs: the icon
# scripts write publish/_icon_check, which is not ours to delete.
clean:
	@rm -rf DevEnv/bin DevEnv/obj DevEnv.Core/bin DevEnv.Core/obj DevEnv.Tests/bin DevEnv.Tests/obj \
		bin obj "$(PUBLISH_DIR)" "$(RELEASE_DIR)" artifacts RELEASE_NOTES.md DevEnv-*.zip
	@echo "[ok] cleaned build output"
