package main

import (
	"bufio"
	"bytes"
	"crypto/rand"
	"crypto/rsa"
	"crypto/sha256"
	"crypto/subtle"
	"crypto/tls"
	"crypto/x509"
	"encoding/base64"
	"encoding/json"
	"encoding/pem"
	"errors"
	"fmt"
	"io"
	"math/big"
	"net"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"strconv"
	"strings"
	"sync"
	"time"
)

const limit = 1 << 20
const port = 48371

type Pair struct {
	Host  string `json:"host"`
	Port  int    `json:"port"`
	Pin   string `json:"pin"`
	Token string `json:"token"`
}
type Query struct {
	Token string  `json:"token"`
	Seen  *string `json:"seen"`
	Text  *string `json:"text"`
	ID    string  `json:"id"`
}
type Reply struct {
	Rev     string  `json:"rev"`
	Text    *string `json:"text"`
	Network string  `json:"network"`
}

func randomID() string {
	var b [32]byte
	rand.Read(b[:])
	return base64.StdEncoding.EncodeToString(b[:])
}
func pin(c *x509.Certificate) string {
	sum := sha256.Sum256(c.RawSubjectPublicKeyInfo)
	return "sha256//" + base64.StdEncoding.EncodeToString(sum[:])
}

type Identity struct {
	Key, Cert []byte
	Token     string
}

func identity(path string) (tls.Certificate, string, error) {
	var id Identity
	data, err := os.ReadFile(path)
	if os.IsNotExist(err) {
		key, e := rsa.GenerateKey(rand.Reader, 2048)
		if e != nil {
			return tls.Certificate{}, "", e
		}
		serial, e := rand.Int(rand.Reader, new(big.Int).Lsh(big.NewInt(1), 125))
		if e != nil {
			return tls.Certificate{}, "", e
		}
		tpl := &x509.Certificate{SerialNumber: serial, NotBefore: time.Now().Add(-time.Hour), NotAfter: time.Now().AddDate(5, 0, 0), KeyUsage: x509.KeyUsageDigitalSignature | x509.KeyUsageKeyEncipherment}
		der, e := x509.CreateCertificate(rand.Reader, tpl, tpl, &key.PublicKey, key)
		if e != nil {
			return tls.Certificate{}, "", e
		}
		id = Identity{pem.EncodeToMemory(&pem.Block{Type: "RSA PRIVATE KEY", Bytes: x509.MarshalPKCS1PrivateKey(key)}), pem.EncodeToMemory(&pem.Block{Type: "CERTIFICATE", Bytes: der}), randomID()}
		data, _ = json.Marshal(id)
		tmp, e := os.CreateTemp(filepath.Dir(path), "identity-")
		if e != nil {
			return tls.Certificate{}, "", e
		}
		defer os.Remove(tmp.Name())
		_, e = tmp.Write(data)
		closeErr := tmp.Close()
		if e != nil {
			return tls.Certificate{}, "", e
		}
		if closeErr != nil {
			return tls.Certificate{}, "", closeErr
		}
		err = os.Link(tmp.Name(), path)
		if os.IsExist(err) {
			return identity(path)
		}
	}
	if err != nil {
		return tls.Certificate{}, "", err
	}
	if json.Unmarshal(data, &id) != nil || len(id.Token) != 44 {
		return tls.Certificate{}, "", errors.New("身份文件损坏")
	}
	cert, err := tls.X509KeyPair(id.Cert, id.Key)
	return cert, id.Token, err
}

type Clipboard interface {
	Read() (string, error)
	Write(string) error
}
type MacClipboard struct{}

func (MacClipboard) Read() (string, error) {
	cmd := exec.Command("/usr/bin/pbpaste", "-Prefer", "txt")
	cmd.Env = append(os.Environ(), "LC_ALL=en_US.UTF-8")
	b, e := cmd.Output()
	return string(b), e
}
func (MacClipboard) Write(s string) error {
	cmd := exec.Command("/usr/bin/pbcopy")
	cmd.Env = append(os.Environ(), "LC_ALL=en_US.UTF-8")
	cmd.Stdin = strings.NewReader(s)
	return cmd.Run()
}
func valid(s string) bool { return len(s) <= limit && !strings.ContainsRune(s, 0) }

type Server struct {
	sync.Mutex
	board                         Clipboard
	token, rev, last, id, network string
	current                       *string
	contact                       time.Time
}

func (s *Server) ServeHTTP(w http.ResponseWriter, r *http.Request) {
	if r.URL.Path != "/sync" || r.Method != "POST" {
		http.NotFound(w, r)
		return
	}
	var q Query
	data, e := io.ReadAll(http.MaxBytesReader(w, r.Body, 7*limit))
	if e != nil || json.Unmarshal(data, &q) != nil || subtle.ConstantTimeCompare([]byte(q.Token), []byte(s.token)) != 1 {
		w.WriteHeader(403)
		return
	}
	if q.Text != nil && (!valid(*q.Text) || len(q.ID) == 0 || len(q.ID) > 128) {
		w.WriteHeader(400)
		return
	}
	s.Lock()
	defer s.Unlock()
	value, e := s.board.Read()
	if e != nil {
		w.WriteHeader(503)
		return
	}
	if value != s.last {
		s.rev = randomID()
		s.last = value
		s.current = nil
		if value != "" && valid(value) {
			s.current = &value
		}
	}
	if q.Text != nil && q.ID != s.id {
		if s.board.Write(*q.Text) != nil {
			w.WriteHeader(503)
			return
		}
		s.id = q.ID
		s.rev = randomID()
		s.last = *q.Text
		s.current = q.Text
	}
	if time.Since(s.contact) > 6*time.Second {
		fmt.Println("已连接 · 双向文本同步中")
	}
	s.contact = time.Now()
	reply := Reply{Rev: s.rev, Network: s.network}
	if q.Seen != nil && *q.Seen != s.rev && s.current != nil && (q.Text == nil || *q.Text != *s.current) {
		reply.Text = s.current
	}
	payload, _ := json.Marshal(reply)
	w.Header().Set("Content-Type", "application/json")
	w.Header().Set("Content-Length", strconv.Itoa(len(payload)))
	w.Write(payload)
}
func client(p Pair) *http.Client {
	config := &tls.Config{MinVersion: tls.VersionTLS12, InsecureSkipVerify: true,
		VerifyConnection: func(cs tls.ConnectionState) error {
			if len(cs.PeerCertificates) == 0 || pin(cs.PeerCertificates[0]) != p.Pin {
				return errors.New("配对证书不匹配")
			}
			return nil
		}}
	return &http.Client{Timeout: 5 * time.Second, Transport: &http.Transport{TLSClientConfig: config, DisableKeepAlives: true}, CheckRedirect: func(*http.Request, []*http.Request) error { return http.ErrUseLastResponse }}
}

type Guest struct {
	board Clipboard
	pair  Pair
	http  *http.Client
	last  string
	q     Query
}

func (g *Guest) tick() error {
	value, e := g.board.Read()
	if e != nil {
		return e
	}
	if g.q.Seen != nil && value != g.last {
		g.q.Text = nil
		g.q.ID = ""
		if value != "" && valid(value) {
			g.q.Text = &value
			g.q.ID = randomID()
		}
	}
	g.last = value
	g.q.Token = g.pair.Token
	data, _ := json.Marshal(g.q)
	resp, e := g.http.Post(fmt.Sprintf("https://%s:%d/sync", g.pair.Host, g.pair.Port), "application/json", bytes.NewReader(data))
	if e != nil {
		return e
	}
	defer resp.Body.Close()
	if resp.StatusCode != 200 {
		return fmt.Errorf("配对请求失败 HTTP %d", resp.StatusCode)
	}
	var a Reply
	if json.NewDecoder(io.LimitReader(resp.Body, 7*limit)).Decode(&a) != nil || a.Rev == "" {
		return errors.New("同步响应无效")
	}
	if a.Text != nil {
		if !valid(*a.Text) {
			return errors.New("文本无效")
		}
		latest, e := g.board.Read()
		if e != nil {
			return e
		}
		if latest == value {
			if e = g.board.Write(*a.Text); e != nil {
				return e
			}
			g.last = *a.Text
		}
	}
	g.q = Query{Seen: &a.Rev}
	return nil
}
func host(home string) error {
	var addresses []string
	ifaces, e := net.Interfaces()
	if e != nil {
		return e
	}
	for _, i := range ifaces {
		if i.Flags&net.FlagUp == 0 || i.Flags&net.FlagLoopback != 0 {
			continue
		}
		addrs, _ := i.Addrs()
		for _, a := range addrs {
			ip, _, _ := net.ParseCIDR(a.String())
			if ip.To4() == nil || !ip.IsGlobalUnicast() {
				continue
			}
			addresses = append(addresses, ip.String())
			fmt.Printf("%d. %s  %s\n", len(addresses), i.Name, ip)
		}
	}
	if len(addresses) == 0 {
		return errors.New("未找到可用的 IPv4 地址")
	}
	n := 1
	if len(addresses) > 1 {
		fmt.Print("选择另一台电脑可访问的地址编号，回车默认 1：")
		line, _ := bufio.NewReader(os.Stdin).ReadString('\n')
		if strings.TrimSpace(line) != "" {
			n, _ = strconv.Atoi(strings.TrimSpace(line))
		}
	}
	if n < 1 || n > len(addresses) {
		return errors.New("地址编号无效")
	}
	addr := addresses[n-1]
	ln, e := net.Listen("tcp4", fmt.Sprintf("%s:%d", addr, port))
	if e != nil {
		return e
	}
	defer ln.Close()
	dir := filepath.Join(home, "Library", "Application Support", "ClipLink")
	if e = os.MkdirAll(dir, 0700); e != nil {
		return e
	}
	cert, token, e := identity(filepath.Join(dir, "identity.json"))
	if e != nil {
		return e
	}
	leaf, e := x509.ParseCertificate(cert.Certificate[0])
	if e != nil {
		return e
	}
	data, _ := json.Marshal(Pair{addr, port, pin(leaf), token})
	file, e := os.CreateTemp(filepath.Join(home, "Downloads"), "ClipLink-pair-*.json")
	if e != nil {
		return e
	}
	_, e = file.Write(data)
	closeErr := file.Close()
	if e != nil {
		return e
	}
	if closeErr != nil {
		return closeErr
	}
	fmt.Println("请把这份配对文件私下传给另一台电脑：", file.Name())
	fmt.Println("等待连接 · 保留此窗口，按 Control+C 停止")
	board := MacClipboard{}
	last, e := board.Read()
	if e != nil {
		return e
	}
	handler := &Server{board: board, token: token, last: last, rev: randomID(), network: "Mac · " + addr}
	server := http.Server{Handler: handler, ReadTimeout: 6 * time.Second, WriteTimeout: 6 * time.Second, MaxHeaderBytes: 16384}
	return server.Serve(tls.NewListener(ln, &tls.Config{Certificates: []tls.Certificate{cert}, MinVersion: tls.VersionTLS12}))
}
func join(path string) error {
	data, e := os.ReadFile(path)
	if e != nil {
		return e
	}
	var p Pair
	if json.Unmarshal(data, &p) != nil || net.ParseIP(p.Host).To4() == nil || p.Port != port || len(p.Token) != 44 || len(p.Pin) != 52 || !strings.HasPrefix(p.Pin, "sha256//") {
		return errors.New("请选择有效的配对文件")
	}
	local, _ := net.InterfaceAddrs()
	for _, a := range local {
		ip, _, _ := net.ParseCIDR(a.String())
		if ip.Equal(net.ParseIP(p.Host)) {
			return errors.New("请使用另一台电脑导出的文件")
		}
	}
	g := Guest{board: MacClipboard{}, pair: p, http: client(p)}
	prev := ""
	for {
		wait := 750 * time.Millisecond
		status := "已连接 · " + p.Host + " · 双向文本同步中"
		if e := g.tick(); e != nil {
			status = "等待重连 · " + e.Error()
			wait = 2 * time.Second
		}
		if status != prev {
			fmt.Println(status)
			prev = status
		}
		time.Sleep(wait)
	}
}
func main() {
	home, err := os.UserHomeDir()
	if err == nil {
		if len(os.Args) == 2 && os.Args[1] == "host" {
			err = host(home)
		} else if len(os.Args) == 3 && os.Args[1] == "join" {
			err = join(os.Args[2])
		} else {
			err = errors.New("请选择创建或加入配对")
		}
	}
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
