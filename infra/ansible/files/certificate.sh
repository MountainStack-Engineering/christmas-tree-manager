#!/bin/sh
# Private certificate for the calls of the app to its own address. The CA signs one
# certificate and its key is thrown away. Usage, as root: certificate.sh <directory>
set -eu
target=$1
umask 077
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
openssl req -x509 -newkey rsa:2048 -nodes -days 1095 -subj "/CN=CTM private CA" -keyout ca.key -out ca.crt
openssl req -newkey rsa:2048 -nodes -subj /CN=ctm.mountainstack.dev -keyout tls.key -out tls.csr
printf '%s\n' subjectAltName=DNS:ctm.mountainstack.dev basicConstraints=CA:FALSE extendedKeyUsage=serverAuth > ext
openssl x509 -req -in tls.csr -CA ca.crt -CAkey ca.key -CAcreateserial -days 1095 -extfile ext -out tls.crt
install -o 1654 -g 1654 -m 0400 tls.key tls.crt "$target"
# Written last: its presence means that all three files are complete.
install -m 0444 ca.crt "$target/ca.crt"
