//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) 2026 Robert S.
//   │
//   │ This program is free software: you can redistribute it and/or modify
//   │ it under the terms of the GNU Affero General Public License as published
//   │ by the Free Software Foundation, version 3.
//   │
//   │ This program is distributed in the hope that it will be useful,
//   │ but WITHOUT ANY WARRANTY; without even the implied warranty of
//   │ MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//   │ GNU Affero General Public License for more details.
//   │
//   │ You should have received a copy of the GNU Affero General Public License
//   │ along with this program.  If not, see https://www.gnu.org/licenses/.
//   │
//   │ This program is distributed with Additional Terms pursuant to Section 7
//   │ of the AGPLv3.  See the LICENSE file in the root directory of this
//   │ project for the complete terms and conditions.
//   │
//   │ https://slskd.org
//   │
//   ├╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌ ╌ ╌╌╌╌ ╌
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈

import dnssd
import Foundation
import SystemConfiguration

/// Opens Soulseek's port on the home router, so other people can connect to this Mac.
///
/// Without it, people behind their own routers cannot connect to someone behind theirs: the user sees fewer search
/// results, and fewer people can download from them. Nicotine+ does this for its users; this is the same for the app's.
///
/// macOS does the work: `DNSServiceNATPortMappingCreate` speaks PCP, NAT-PMP and UPnP IGD to the router, renews the
/// mapping while it is held, follows the router and the network as they change, and removes it when it is let go or the
/// app ends. This holds it, and says what came of it.
final class PortMapper {
    enum Status: Equatable {
        case off
        /// Asked; no answer from the router yet.
        case opening
        /// Open: people reach this Mac at `address`:`external`, which the router forwards to `local`.
        case open(address: String, local: Int, external: Int)
        /// The router speaks none of the protocols, or has them switched off.
        case unsupported
        case disabled
        /// The router opened the port, but it is itself behind another network address translation, such as an
        /// internet provider's: nothing on the user's side can open that one.
        case doubleNAT
        /// No answer in the time allowed. A router with UPnP and NAT-PMP switched off says nothing at all, and macOS
        /// goes on asking without ever reporting it; so silence is the answer, and is told as one. Still asked: an
        /// answer that comes later replaces this.
        case noAnswer
        /// No answer, and the Mac's main route is a VPN: others reach the user at the VPN's address, which no home
        /// router can open a port on.
        case vpn(String)
        case failed(Int32)
    }

    /// How long the router has to answer before its silence is taken as one.
    static let patience: TimeInterval = 20

    /// Called on the main queue as the status changes.
    var onChange: ((Status) -> Void)?

    private(set) var status: Status = .off {
        didSet { if status != oldValue { onChange?(status) } }
    }

    private var service: DNSServiceRef?
    private var deadline: DispatchWorkItem?

    /// Holds a mapping of TCP `port` on this Mac, asking the router for the same port outside.
    func start(port: Int) {
        stop()
        status = .opening

        var ref: DNSServiceRef?
        let context = Unmanaged.passUnretained(self).toOpaque()

        let error = DNSServiceNATPortMappingCreate(
            &ref,
            0,
            0, // the primary interface
            DNSServiceProtocol(kDNSServiceProtocol_TCP),
            UInt16(port).bigEndian,
            UInt16(port).bigEndian,
            0, // the system's renewal period
            { _, _, _, errorCode, externalAddress, _, internalPort, externalPort, _, context in
                guard let context else { return }
                let mapper = Unmanaged<PortMapper>.fromOpaque(context).takeUnretainedValue()
                mapper.answered(
                    error: errorCode,
                    address: externalAddress,
                    local: Int(UInt16(bigEndian: internalPort)),
                    external: Int(UInt16(bigEndian: externalPort)))
            },
            context)

        guard error == kDNSServiceErr_NoError, let ref else {
            status = .failed(error)
            return
        }

        DNSServiceSetDispatchQueue(ref, .main)
        service = ref

        let deadline = DispatchWorkItem { [weak self] in
            guard let self, self.status == .opening else { return }
            self.status = self.silence()
        }

        self.deadline = deadline
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.patience, execute: deadline)
    }

    /// Says again what silence from the router means, as the network may have changed since: a VPN switched on or off.
    func recheck() {
        switch status {
        case .noAnswer, .vpn:
            status = silence()
        default:
            break
        }
    }

    private func silence() -> Status {
        if let primary = Self.primaryInterface(), ["utun", "ipsec", "ppp", "tun", "tap"].contains(where: primary.hasPrefix) {
            return .vpn(primary)
        }

        return .noAnswer
    }

    /// The interface macOS sends traffic out of by default, as its network configuration says (no traffic needed).
    static func primaryInterface() -> String? {
        guard let global = SCDynamicStoreCopyValue(nil, "State:/Network/Global/IPv4" as CFString) as? [String: Any] else {
            return nil
        }

        return global["PrimaryInterface"] as? String
    }

    /// Lets the mapping go: macOS removes it from the router.
    func stop() {
        deadline?.cancel()
        deadline = nil

        if let service {
            DNSServiceRefDeallocate(service)
        }

        service = nil
        status = .off
    }

    private func answered(error: DNSServiceErrorType, address: UInt32, local: Int, external: Int) {
        switch Int(error) {
        case Int(kDNSServiceErr_NoError):
            // external port 0: the router is still being asked
            status = external == 0 ? .opening : .open(address: Self.format(address), local: local, external: external)
        case Int(kDNSServiceErr_DoubleNAT):
            status = .doubleNAT
        case Int(kDNSServiceErr_NATPortMappingUnsupported):
            status = .unsupported
        case Int(kDNSServiceErr_NATPortMappingDisabled):
            status = .disabled
        default:
            status = .failed(error)
        }
    }

    /// What `status` means for the user: whether others can connect, and if not, why and what still works.
    static func describe(_ status: Status, short: Bool = false) -> String {
        switch status {
        case .off:
            return short ? "Router port: off" : "Off. You can still search and download, but fewer people can connect to you."
        case .opening:
            return short ? "Router port: asking the router…" : "Asking your router to open Soulseek\u{2019}s port…"
        case let .open(address, _, external):
            return short
                ? "Router port \(external): open"
                : "Open: other people can connect to you, at \(address) port \(external)."
        case .unsupported:
            return short
                ? "Router port: not supported by the router"
                : "Your router does not open ports for apps (it has neither UPnP nor NAT-PMP). You can still search and download, but fewer people can connect to you."
        case .disabled:
            return short
                ? "Router port: switched off in the router"
                : "Your router can open ports for apps, but that is switched off in its settings (look for UPnP or NAT-PMP). You can still search and download, but fewer people can connect to you."
        case .doubleNAT:
            return short
                ? "Router port: behind a second router"
                : "Your router is itself behind another one, such as your internet provider\u{2019}s, and that one cannot be asked to open a port. You can still search and download, but fewer people can connect to you."
        case .noAnswer:
            return short
                ? "Router port: the router did not answer"
                : "Your router did not answer. It may not open ports for apps, or have that switched off in its settings (look for UPnP or NAT-PMP). You can still search and download, but fewer people can connect to you."
        case .vpn:
            return short
                ? "Router port: not possible through a VPN"
                : "Your internet goes through a VPN, so other people reach you at the VPN\u{2019}s address, and no router at home can open a port there. You can still search and download, but fewer people can connect to you. Some VPNs can forward a port themselves; Soulseek\u{2019}s is the one below."
        case let .failed(code):
            return short ? "Router port: could not open (\(code))" : "The port could not be opened (error \(code)). You can still search and download, but fewer people can connect to you."
        }
    }

    /// A four-byte IPv4 address in network byte order, as text.
    private static func format(_ address: UInt32) -> String {
        let bytes = withUnsafeBytes(of: address) { Array($0) }
        return bytes.map(String.init).joined(separator: ".")
    }

    deinit {
        if let service {
            DNSServiceRefDeallocate(service)
        }
    }
}
