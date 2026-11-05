#!/usr/bin/env bash
# A stable local code-signing identity for azMUD's macOS builds.
#
#   build/macos-signing.sh create     make the identity (once; does nothing if it exists)
#   build/macos-signing.sh show       print the identity's SHA-1 and where it lives
#   build/macos-signing.sh unlock     unlock its keychain (package-macos.sh does this itself)
#   build/macos-signing.sh delete     remove it (builds go back to ad-hoc signing)
#
# Why: an ad-hoc signature ("codesign -s -") is a new code identity for every build, so the macOS Keychain treats each
# build as a different app and asks the user (for the login keychain's password) before it may read a password an
# earlier build saved. A build signed with the same certificate every time keeps the same designated requirement
# (identifier "com.azmud.client" and certificate leaf = H"…"), so the Keychain trusts the next build as it did the last.
# That is the access list only: without an Apple Team ID each build is still a partition of its own (cdhash:…), so an
# item a build saved through Security.framework asks once more for every new build. azMUD therefore reaches the Keychain
# through /usr/bin/security by default (KeychainAccess = tool; SecurityToolCredentialStore), which no build is asked for.
#
# The identity is a self-signed code-signing certificate in a keychain of its own, outside the repository and outside
# the login keychain: $AZMUD_SIGNING_DIR (default ~/.azMUD-signing)/azMUD-signing.keychain-db, whose random password is in
# keychain-password next to it (both readable only by you). The keychain is not added to your keychain search list.
# It is not a Developer ID: Gatekeeper still treats the app as unidentified (right-click › Open the first time), and it
# cannot be notarized. build/package-macos.sh uses it automatically when it exists (--adhoc turns that off).
set -euo pipefail

DIR="${AZMUD_SIGNING_DIR:-$HOME/.azMUD-signing}"
KEYCHAIN="$DIR/azMUD-signing.keychain-db"
PASSFILE="$DIR/keychain-password"
NAME="azMUD Local Code Signing"

password() { cat "$PASSFILE"; }

unlock() {
  [ -f "$KEYCHAIN" ] || { echo "no signing identity: run $0 create" >&2; exit 1; }
  security unlock-keychain -p "$(password)" "$KEYCHAIN"
}

# The SHA-1 of the identity's certificate (what codesign -s takes).
identity_hash() {
  security find-identity -p codesigning "$KEYCHAIN" 2>/dev/null \
    | awk -v n="\"$NAME\"" 'index($0, n) { print $2; exit }'
}

create() {
  if [ -f "$KEYCHAIN" ]; then
    echo "The signing identity already exists: $KEYCHAIN"
    return
  fi
  mkdir -p "$DIR"
  chmod 700 "$DIR"
  local tmp saved
  tmp="$(mktemp -d -t azmud-signing)"
  trap 'rm -rf "$tmp"' RETURN
  (umask 077; openssl rand -hex 24 > "$PASSFILE")

  cat > "$tmp/cert.cnf" <<EOF
[req]
distinguished_name = dn
x509_extensions = ext
prompt = no
[dn]
CN = $NAME
[ext]
basicConstraints = critical, CA:false
keyUsage = critical, digitalSignature
extendedKeyUsage = critical, codeSigning
subjectKeyIdentifier = hash
EOF
  # macOS's own LibreSSL writes a PKCS#12 file the Security framework reads (OpenSSL 3 needs -legacy for that).
  local ssl=/usr/bin/openssl
  [ -x "$ssl" ] || ssl=openssl
  "$ssl" req -x509 -newkey rsa:2048 -nodes -days 3650 -config "$tmp/cert.cnf" \
    -keyout "$tmp/key.pem" -out "$tmp/cert.pem" 2>/dev/null
  local p12pass
  p12pass="$(openssl rand -hex 16)"
  if ! "$ssl" pkcs12 -export -inkey "$tmp/key.pem" -in "$tmp/cert.pem" -name "$NAME" \
         -out "$tmp/identity.p12" -passout "pass:$p12pass" 2>/dev/null; then
    "$ssl" pkcs12 -export -legacy -inkey "$tmp/key.pem" -in "$tmp/cert.pem" -name "$NAME" \
      -out "$tmp/identity.p12" -passout "pass:$p12pass"
  fi

  # create-keychain adds the new keychain to the search list: put the list back as it was.
  saved="$(security list-keychains -d user | sed -e 's/^[[:space:]]*"//' -e 's/"$//')"
  security create-keychain -p "$(password)" "$KEYCHAIN"
  # shellcheck disable=SC2086
  (IFS=$'\n'; security list-keychains -d user -s $saved)
  security set-keychain-settings "$KEYCHAIN"            # no auto-lock timeout
  security unlock-keychain -p "$(password)" "$KEYCHAIN"
  security import "$tmp/identity.p12" -k "$KEYCHAIN" -P "$p12pass" -T /usr/bin/codesign >/dev/null
  # Let codesign use the key without asking (the "partition list" of macOS 10.12 and later).
  security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "$(password)" "$KEYCHAIN" >/dev/null
  echo "Created the signing identity \"$NAME\" ($(identity_hash)) in $KEYCHAIN"
}

case "${1:-show}" in
  create) create ;;
  unlock) unlock ;;
  show)
    if [ -f "$KEYCHAIN" ]; then
      echo "identity: $NAME"
      echo "sha1:     $(identity_hash)"
      echo "keychain: $KEYCHAIN"
    else
      echo "no signing identity (run $0 create)"
    fi ;;
  hash) identity_hash ;;
  keychain) echo "$KEYCHAIN" ;;
  delete)
    if [ -f "$KEYCHAIN" ]; then security delete-keychain "$KEYCHAIN" 2>/dev/null || rm -f "$KEYCHAIN"; fi
    rm -f "$PASSFILE"
    echo "Removed the signing identity." ;;
  *) sed -n '2,20p' "$0"; exit 2 ;;
esac
