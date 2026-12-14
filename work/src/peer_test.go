package main

import (
	"crypto/tls"
	"crypto/x509"
	"net"
	"net/http/httptest"
	"path/filepath"
	"strings"
	"testing"
)

type memory struct {
	value  string
	writes int
}

func (m *memory) Read() (string, error) { return m.value, nil }
func (m *memory) Write(v string) error  { m.value = v; m.writes++; return nil }
func TestPair(t *testing.T) {
	path := filepath.Join(t.TempDir(), "identity.json")
	cert, token, e := identity(path)
	if e != nil {
		t.Fatal(e)
	}
	_, again, e := identity(path)
	if e != nil || again != token {
		t.Fatal("persistence")
	}
	leaf, _ := x509.ParseCertificate(cert.Certificate[0])
	a, b := &memory{value: "old host"}, &memory{value: "old guest"}
	handler := &Server{board: a, token: token, last: a.value, rev: randomID()}
	server := httptest.NewUnstartedServer(handler)
	server.TLS = &tls.Config{Certificates: []tls.Certificate{cert}}
	server.StartTLS()
	defer server.Close()
	p := Pair{"127.0.0.1", server.Listener.Addr().(*net.TCPAddr).Port, pin(leaf), token}
	g := Guest{board: b, pair: p, http: client(p)}
	sync := func() {
		if e := g.tick(); e != nil {
			t.Fatal(e)
		}
	}
	sync()
	if a.value == b.value {
		t.Fatal("initial overwrite")
	}
	a.value = "Mac A 中文😀\n测试"
	sync()
	if b.value != a.value {
		t.Fatal("receive")
	}
	b.value = "Mac B"
	sync()
	sync()
	if a.value != b.value || a.writes != 1 {
		t.Fatal("echo")
	}
	b.value = strings.Repeat("z", limit)
	sync()
	if a.value != b.value {
		t.Fatal("1 MiB")
	}
	b.value += "a"
	sync()
	if len(a.value) != limit {
		t.Fatal("oversize")
	}
	g.pair.Token = "bad"
	if g.tick() == nil {
		t.Fatal("bad token accepted")
	}
	p.Pin = "bad"
	g.pair = p
	g.http = client(p)
	if g.tick() == nil {
		t.Fatal("bad pin accepted")
	}
}
