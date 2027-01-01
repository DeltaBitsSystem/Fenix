#!/usr/bin/env bash
# Runs scripts/sync.fsx on throwaway repositories: a Fenix whose gates look for a word, and games that do the same.
set -euo pipefail
script="$(cd "$(dirname "$0")" && pwd)/sync.fsx"
root="$(mktemp -d)"
trap 'rm -rf "$root"' EXIT
cd "$root"
export GIT_AUTHOR_NAME=test GIT_AUTHOR_EMAIL=test@example.com GIT_COMMITTER_NAME=test GIT_COMMITTER_EMAIL=test@example.com

commit() { git -C "$1" add -A && git -C "$1" commit -qm "$2"; }
fenix() { git -C "$1/external/Fenix" rev-parse HEAD; }
pin() { git -C "$1" rev-parse HEAD:external/Fenix; }

fail() {
  echo "test-sync: $*" >&2
  cat "$root/log" >&2
  exit 1
}

sync() {
  local wanted=$1 code=0
  dotnet fsi "$2/scripts/sync.fsx" > "$root/log" 2>&1 || code=$?
  [[ $code -eq $wanted ]] || fail "exit code $code instead of $wanted"
}

says() { grep -q "$1" "$root/log" || fail "the report lacks: $1"; }

git init -q -b main Fenix
mkdir Fenix/scripts
cp "$script" Fenix/scripts/
printf '#!/usr/bin/env bash\ngrep -q good state\n' > Fenix/scripts/gates.sh
chmod +x Fenix/scripts/gates.sh
echo good > Fenix/state
commit Fenix first

for game in One Two; do
  git init -q -b main $game
  git clone -q Fenix $game/external/Fenix
  printf '[submodule "external/Fenix"]\n\tpath = external/Fenix\n\turl = ../Fenix\n\tcheck = ! grep -q breaks%s external/Fenix/state\n' $game > $game/.gitmodules
  echo code > $game/code
  git -C $game add -A 2> /dev/null
  git -C $game commit -qm first
  git -C $game submodule -q absorbgitdirs 2> /dev/null
done

old=$(git -C Fenix rev-parse main)

echo "good, better" > One/external/Fenix/state
sync 1 One/external/Fenix
says "changes without a commit"

commit One/external/Fenix better
sync 0 One/external/Fenix
new=$(git -C Fenix rev-parse main)
[[ $new != "$old" && $(pin One) == "$new" && $(pin Two) == "$new" ]] || fail "both games should have the new Fenix"
[[ -z $(git -C One status --porcelain)$(git -C Two status --porcelain)$(git -C Fenix status --porcelain) ]] || fail "something was left without a commit"

sync 0 Fenix
says "already passed"
says "One: already there"

echo bad > Two/external/Fenix/state
commit Two/external/Fenix bad
sync 1 Two/external/Fenix
says "does not pass its gates"
[[ $(git -C Fenix rev-parse main) == "$new" && $(pin One) == "$new" ]] || fail "a Fenix that fails must go nowhere"
git -C Two/external/Fenix reset -q --hard "$new"

echo "good, breaksTwo" > One/external/Fenix/state
commit One/external/Fenix "breaks Two"
sync 1 One/external/Fenix
says "One: passed"
says "Two: FAILED"
[[ $(pin Two) == "$new" && $(fenix Two) == "$new" && -z $(git -C Two status --porcelain) ]] || fail "Two should keep its Fenix"

echo other > Two/external/Fenix/other
commit Two/external/Fenix other
echo good > Fenix/state
commit Fenix "mends Two"
sync 0 Two/external/Fenix
says "on top of it"
[[ $(pin One) == "$(pin Two)" && -f One/external/Fenix/other && $(cat Two/external/Fenix/state) == good ]] || fail "work from both sides should be joined"

echo "good, left" > Fenix/state
commit Fenix left
echo "good, right" > Two/external/Fenix/state
commit Two/external/Fenix right
mine=$(fenix Two)
sync 1 Two/external/Fenix
says "conflict"
[[ $(fenix Two) == "$mine" && -z $(git -C Two/external/Fenix status --porcelain) ]] || fail "a conflict must leave the commits as they were"

echo changed > One/code
sync 0 Fenix
says "One: SKIPPED, it has changes"
says "Two: SKIPPED, external/Fenix has commits"
[[ $(cat One/code) == changed ]] || fail "uncommitted work must stay"

echo "sync.fsx: every case passed."
