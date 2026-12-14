#!/usr/bin/env python3
"""
Tiny FTP server used only for PowerFTP's integration tests.

Supports the login, navigation, LIST, NLST, PASV/EPSV, RETR, STOR, SIZE,
MDTM, DELE, MKD, RMD, RNFR/RNTO, and QUIT commands that the client needs.
It is deliberately small and is not intended to be a secure or general FTP
server. Explicit TLS (AUTH TLS / PBSZ / PROT P) is supported when a
certificate and key are provided.
"""
import argparse
import os
import posixpath
import socket
import socketserver
import ssl
import sys
import time
from datetime import datetime, timezone

MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun",
          "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]


class FtpServer(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True

    def __init__(self, address, root, username, password, tls_context=None, verbose=False):
        self.root = os.path.abspath(root)
        self.username = username
        self.password = password
        self.tls_context = tls_context
        self.verbose = verbose
        socketserver.ThreadingTCPServer.__init__(self, address, FtpHandler)


class FtpHandler(socketserver.StreamRequestHandler):
    def setup(self):
        socketserver.StreamRequestHandler.setup(self)
        self.cwd = "/"
        self.authed = False
        self.pending_user = None
        self.passive = None
        self.rename_from = None
        self.prot_p = False
        self.tls_active = False

    def finish(self):
        self.close_passive()
        try:
            socketserver.StreamRequestHandler.finish(self)
        except Exception:
            pass

    def log(self, text):
        if self.server.verbose:
            sys.stderr.write("[mock-ftp pid=%s] %s\n" % (os.getpid(), text))
            sys.stderr.flush()

    def send_line(self, text):
        self.wfile.write((text + "\r\n").encode("utf-8"))
        self.wfile.flush()

    def reply(self, code, text):
        self.send_line("%d %s" % (code, text))

    # ---------- path helpers ----------
    def virtual_path(self, arg):
        if not arg:
            return self.cwd
        if arg.startswith("/"):
            path = posixpath.normpath(arg)
        else:
            path = posixpath.normpath(posixpath.join(self.cwd, arg))
        if not path.startswith("/"):
            path = "/" + path
        return path

    def fs_path(self, virtual):
        relative = virtual.lstrip("/")
        candidate = os.path.realpath(os.path.join(self.server.root, *relative.split("/"))) if relative else os.path.realpath(self.server.root)
        root = os.path.realpath(self.server.root)
        if candidate != root and not candidate.startswith(root + os.sep):
            raise ValueError("path escapes server root")
        return candidate

    # ---------- data channel helpers ----------
    def close_passive(self):
        if self.passive is not None:
            try:
                self.passive.close()
            except Exception:
                pass
            self.passive = None

    def open_passive(self):
        self.close_passive()
        host = self.connection.getsockname()[0]
        listener = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        listener.bind((host, 0))
        listener.listen(1)
        listener.settimeout(10)
        self.passive = listener
        return listener.getsockname()[1], host

    def accept_data(self):
        listener = self.passive
        self.passive = None
        if listener is None:
            raise RuntimeError("no passive listener")
        try:
            conn, _ = listener.accept()
        finally:
            try:
                listener.close()
            except Exception:
                pass
        if self.prot_p:
            if self.server.tls_context is None:
                conn.close()
                raise RuntimeError("TLS requested but not configured")
            conn = self.server.tls_context.wrap_socket(conn, server_side=True)
        conn.settimeout(15)
        return conn

    # ---------- command handlers ----------
    def handle(self):
        self.reply(220, "PowerFTP mock FTP server ready.")
        while True:
            try:
                raw = self.rfile.readline(65536)
            except (OSError, ssl.SSLError):
                break
            if not raw:
                break
            line = raw.decode("utf-8", "replace").rstrip("\r\n")
            if not line:
                continue
            self.log("<- " + line)
            if " " in line:
                command, arg = line.split(" ", 1)
            else:
                command, arg = line, ""
            command = command.upper()
            arg = arg.strip()
            try:
                keep_going = self.dispatch(command, arg)
            except (BrokenPipeError, ConnectionResetError, ssl.SSLError, OSError) as ex:
                self.log("socket error: %s" % ex)
                break
            except Exception as ex:
                self.log("handler error: %s" % ex)
                try:
                    self.reply(451, "Requested action aborted: %s" % ex)
                except Exception:
                    pass
                keep_going = True
            if keep_going is False:
                break

    def dispatch(self, command, arg):
        if command == "USER":
            self.pending_user = arg
            self.authed = False
            self.reply(331, "Password required for " + (arg or "user") + ".")
            return True
        if command == "PASS":
            user = self.pending_user or ""
            ok = (user == self.server.username and arg == self.server.password) or user == "anonymous"
            if ok:
                self.authed = True
                self.reply(230, "Login successful.")
            else:
                self.reply(530, "Login incorrect.")
            return True
        if command == "QUIT":
            self.reply(221, "Goodbye.")
            return False
        if command == "NOOP":
            self.reply(200, "NOOP ok.")
            return True
        if command == "SYST":
            self.reply(215, "UNIX Type: L8")
            return True
        if command == "FEAT":
            self.send_line("211-Features:")
            self.send_line(" UTF8")
            self.send_line(" PASV")
            self.send_line(" EPSV")
            if self.server.tls_context is not None:
                self.send_line(" AUTH TLS")
                self.send_line(" PBSZ")
                self.send_line(" PROT")
            self.send_line("211 End")
            return True
        if command == "OPTS":
            self.reply(200, "Options accepted.")
            return True
        if command == "AUTH":
            if arg.upper() != "TLS":
                self.reply(504, "Only AUTH TLS is supported.")
                return True
            if self.server.tls_context is None:
                self.reply(502, "TLS is not configured on this server.")
                return True
            if self.tls_active:
                self.reply(503, "TLS is already active.")
                return True
            self.reply(234, "AUTH TLS ok.")
            self.connection = self.server.tls_context.wrap_socket(self.connection, server_side=True)
            self.rfile = self.connection.makefile("rb")
            self.wfile = self.connection.makefile("wb")
            self.tls_active = True
            self.log("TLS control channel established")
            return True
        if command == "PBSZ":
            self.reply(200, "PBSZ=0")
            return True
        if command == "PROT":
            if arg.upper() == "P":
                self.prot_p = True
                self.reply(200, "Protection level set to Private.")
            else:
                self.prot_p = False
                self.reply(200, "Protection level set to Clear.")
            return True
        if command == "HELP":
            self.reply(214, "Commands: USER PASS SYST FEAT OPTS PWD CWD CDUP TYPE PASV EPSV LIST NLST RETR STOR SIZE MDTM DELE MKD RMD RNFR RNTO NOOP QUIT")
            return True
        if command == "STAT":
            self.reply(211, "PowerFTP mock FTP server")
            return True
        if command in ("TYPE", "MODE", "STRU", "ALLO"):
            self.reply(200, "Command accepted.")
            return True

        if not self.authed:
            self.reply(530, "Please login with USER and PASS.")
            return True

        if command == "PWD" or command == "XPWD":
            self.reply(257, '"' + self.cwd.replace('"', '""') + '" is the current directory.')
            return True
        if command == "CWD" or command == "XCWD":
            virtual = self.virtual_path(arg)
            try:
                if os.path.isdir(self.fs_path(virtual)):
                    self.cwd = virtual
                    self.reply(250, "Directory changed to " + virtual + ".")
                else:
                    self.reply(550, "Failed to change directory.")
            except ValueError:
                self.reply(550, "Invalid path.")
            return True
        if command == "CDUP" or command == "XCUP":
            parent = posixpath.dirname(self.cwd.rstrip("/")) or "/"
            self.cwd = parent if parent.startswith("/") else "/" + parent
            self.reply(250, "Directory changed to " + self.cwd + ".")
            return True
        if command == "PASV":
            port, host = self.open_passive()
            numbers = host.split(".")
            if len(numbers) != 4:
                numbers = ["127", "0", "0", "1"]
            self.reply(227, "Entering Passive Mode (%s,%d,%d)." % (",".join(numbers), port // 256, port % 256))
            return True
        if command == "EPSV":
            port, _ = self.open_passive()
            self.reply(229, "Entering Extended Passive Mode (|||%d|)." % port)
            return True
        if command == "PORT":
            self.close_passive()
            self.reply(502, "Active mode is not supported by the mock server. Use passive mode.")
            return True

        if command in ("LIST", "NLST"):
            return self.handle_listing(command == "NLST", arg)
        if command == "RETR":
            return self.handle_retr(arg)
        if command == "STOR":
            return self.handle_stor(arg)
        if command == "APPE":
            self.reply(502, "APPE is not supported by the mock server.")
            return True
        if command == "SIZE":
            try:
                path = self.fs_path(self.virtual_path(arg))
                if os.path.isfile(path):
                    self.reply(213, str(os.path.getsize(path)))
                else:
                    self.reply(550, "Could not get file size.")
            except ValueError:
                self.reply(550, "Invalid path.")
            return True
        if command == "MDTM":
            try:
                path = self.fs_path(self.virtual_path(arg))
                if os.path.isfile(path):
                    stamp = datetime.fromtimestamp(os.path.getmtime(path), timezone.utc)
                    self.reply(213, stamp.strftime("%Y%m%d%H%M%S"))
                else:
                    self.reply(550, "Could not get file modification time.")
            except ValueError:
                self.reply(550, "Invalid path.")
            return True
        if command == "DELE":
            try:
                path = self.fs_path(self.virtual_path(arg))
                if os.path.isfile(path):
                    os.remove(path)
                    self.reply(250, "File deleted.")
                else:
                    self.reply(550, "Could not delete file.")
            except ValueError:
                self.reply(550, "Invalid path.")
            return True
        if command in ("MKD", "XMKD"):
            virtual = self.virtual_path(arg)
            try:
                path = self.fs_path(virtual)
                if os.path.exists(path):
                    self.reply(550, "Directory already exists.")
                else:
                    os.mkdir(path)
                    self.reply(257, '"' + virtual.replace('"', '""') + '" created.')
            except ValueError:
                self.reply(550, "Invalid path.")
            return True
        if command in ("RMD", "XRMD"):
            try:
                path = self.fs_path(self.virtual_path(arg))
                if os.path.isdir(path):
                    os.rmdir(path)
                    self.reply(250, "Directory removed.")
                else:
                    self.reply(550, "Could not remove directory.")
            except (ValueError, OSError):
                self.reply(550, "Could not remove directory.")
            return True
        if command == "RNFR":
            try:
                path = self.fs_path(self.virtual_path(arg))
                if os.path.exists(path):
                    self.rename_from = self.virtual_path(arg)
                    self.reply(350, "Ready for RNTO.")
                else:
                    self.reply(550, "File or directory not found.")
            except ValueError:
                self.reply(550, "Invalid path.")
            return True
        if command == "RNTO":
            if not self.rename_from:
                self.reply(503, "RNFR required first.")
                return True
            try:
                source = self.fs_path(self.rename_from)
                target = self.fs_path(self.virtual_path(arg))
                if os.path.exists(target):
                    self.reply(553, "Target already exists.")
                else:
                    os.rename(source, target)
                    self.reply(250, "Rename successful.")
            except (ValueError, OSError):
                self.reply(550, "Rename failed.")
            finally:
                self.rename_from = None
            return True
        if command == "ABOR":
            self.close_passive()
            self.reply(226, "Abort successful.")
            return True
        if command == "REST":
            self.reply(502, "REST is not supported by the mock server.")
            return True

        self.reply(502, "Command not implemented.")
        return True

    # ---------- listings and transfers ----------
    def parse_list_target(self, arg):
        if not arg:
            return self.cwd
        parts = arg.split()
        path_parts = []
        seen_path = False
        for part in parts:
            if not seen_path and part.startswith("-"):
                continue
            seen_path = True
            path_parts.append(part)
        if not path_parts:
            return self.cwd
        return self.virtual_path(" ".join(path_parts))

    def format_entry(self, name, full_path, stat_result):
        is_dir = os.path.isdir(full_path)
        perms = "drwxr-xr-x" if is_dir else "-rw-r--r--"
        size = 0 if is_dir else stat_result.st_size
        mtime = datetime.fromtimestamp(stat_result.st_mtime)
        if abs(time.time() - stat_result.st_mtime) < 15552000:
            date_text = "%s %02d %02d:%02d" % (MONTHS[mtime.month - 1], mtime.day, mtime.hour, mtime.minute)
        else:
            date_text = "%s %02d  %04d" % (MONTHS[mtime.month - 1], mtime.day, mtime.year)
        return "%s 1 owner group %d %s %s" % (perms, size, date_text, name)

    def build_listing(self, command, arg):
        virtual = self.parse_list_target(arg)
        try:
            full = self.fs_path(virtual)
        except ValueError:
            return None
        lines = []
        try:
            if os.path.isdir(full):
                names = sorted(os.listdir(full), key=lambda value: value.lower())
                for name in names:
                    path = os.path.join(full, name)
                    try:
                        stat_result = os.stat(path)
                    except OSError:
                        continue
                    if command == "NLST":
                        lines.append(name)
                    else:
                        lines.append(self.format_entry(name, path, stat_result))
            elif os.path.isfile(full):
                parent_virtual = posixpath.dirname(virtual.rstrip("/")) or "/"
                name = posixpath.basename(virtual)
                if command == "NLST":
                    lines.append(name)
                else:
                    lines.append(self.format_entry(name, full, os.stat(full)))
            else:
                return None
        except OSError:
            return None
        return "\r\n".join(lines) + ("\r\n" if lines else "")

    def handle_listing(self, names_only, arg):
        text = self.build_listing("NLST" if names_only else "LIST", arg)
        if text is None:
            self.reply(550, "Failed to list directory.")
            return True
        self.reply(150, "Here comes the directory listing.")
        try:
            conn = self.accept_data()
            try:
                conn.sendall(text.encode("utf-8"))
            finally:
                try:
                    conn.shutdown(socket.SHUT_WR)
                except Exception:
                    pass
                conn.close()
            self.reply(226, "Directory send OK.")
        except Exception as ex:
            self.log("listing failed: %s" % ex)
            self.reply(426, "Connection closed; transfer aborted.")
        return True

    def handle_retr(self, arg):
        try:
            virtual = self.virtual_path(arg)
            path = self.fs_path(virtual)
        except ValueError:
            self.reply(550, "Invalid path.")
            return True
        if not os.path.isfile(path):
            self.reply(550, "Failed to open file.")
            return True
        self.reply(150, "Opening BINARY mode data connection.")
        try:
            conn = self.accept_data()
            try:
                with open(path, "rb") as source:
                    while True:
                        chunk = source.read(65536)
                        if not chunk:
                            break
                        conn.sendall(chunk)
            finally:
                conn.close()
            self.reply(226, "Transfer complete.")
        except Exception as ex:
            self.log("RETR failed: %s" % ex)
            self.reply(426, "Connection closed; transfer aborted.")
        return True

    def handle_stor(self, arg):
        try:
            virtual = self.virtual_path(arg)
            path = self.fs_path(virtual)
        except ValueError:
            self.reply(550, "Invalid path.")
            return True
        if not os.path.isdir(os.path.dirname(path)):
            self.reply(553, "Could not create file: parent directory does not exist.")
            return True
        try:
            target = open(path, "wb")
        except OSError:
            self.reply(550, "Could not create file.")
            return True
        self.reply(150, "Ok to send data.")
        try:
            conn = self.accept_data()
            try:
                while True:
                    chunk = conn.recv(65536)
                    if not chunk:
                        break
                    target.write(chunk)
            finally:
                target.close()
                conn.close()
            self.reply(226, "Transfer complete.")
        except Exception as ex:
            self.log("STOR failed: %s" % ex)
            try:
                target.close()
            except Exception:
                pass
            self.reply(426, "Connection closed; transfer aborted.")
        return True


def main():
    parser = argparse.ArgumentParser(description="PowerFTP mock FTP server (test use only)")
    parser.add_argument("--root", required=True)
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=2121)
    parser.add_argument("--user", default="test")
    parser.add_argument("--password", default="secret")
    parser.add_argument("--port-file", default="")
    parser.add_argument("--tls-cert", default="")
    parser.add_argument("--tls-key", default="")
    parser.add_argument("--verbose", action="store_true")
    args = parser.parse_args()

    os.makedirs(args.root, exist_ok=True)
    tls_context = None
    if args.tls_cert and args.tls_key:
        tls_context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        tls_context.load_cert_chain(args.tls_cert, args.tls_key)
        # FTP data connections benefit from session reuse on older clients.
        try:
            tls_context.maximum_version = ssl.TLSVersion.TLSv1_2
        except Exception:
            pass

    server = FtpServer((args.host, args.port), args.root, args.user, args.password, tls_context, args.verbose)
    actual_host, actual_port = server.server_address[0], server.server_address[1]
    if args.port_file:
        with open(args.port_file, "w", encoding="ascii") as handle:
            handle.write(str(actual_port))
    print("READY %s:%d" % (actual_host, actual_port), flush=True)
    try:
        server.serve_forever(poll_interval=0.1)
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
