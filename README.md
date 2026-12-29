# RDP Studio

[Website](https://mikelbn.github.io/rdp-studio/) | [Download](https://github.com/MikeLBN/rdp-studio/releases/latest/download/RDPStudio.exe) | [Help](https://github.com/MikeLBN/rdp-studio/wiki)

![The catalog in dark mode](docs/catalog.png)

Remote Desktop with everything Windows hides, a catalog of your PCs, and a look at who is signed in before you connect.

RDP Studio uses the Remote Desktop control that is already in Windows 10 and 11. It adds the interface Microsoft left out.

One small `.exe`, built on WPF and the .NET Framework that ship with Windows. Nothing to install.

- **A catalog of PCs** as tiles, each with whether its user is signed in.
- **Your own categories, with conditions.** A category can be available only on a certain network (Wi-Fi or cable), only while Tailscale is connected, or only with another VPN. Otherwise its PCs are grayed out, and it says why.
- **Asks before it connects.** A connection with a user name looks only at that user. For one without, your rules decide what happens when someone is using the PC: connect when they have been away for an hour, ask when they were there more recently, or never interrupt. All of it is adjustable, for every PC or for one.
- **The options Windows hides:** scaling, resolution that follows the window, only some of your monitors, sound quality, relative mouse, Remote Credential Guard, Restricted Admin, keep-alive, leaving on your own after a while, and more. Each one is explained and marked.
- **Defaults for every PC,** and only the differences per PC.
- Rules that pick the address: the PC's own at home, Tailscale elsewhere. RDP Studio starts Tailscale when it has to.
- Shortcuts that connect right away.
- Reads and writes `.rdp` files. Drop yours on the window.
- Follows Windows' light or dark mode and accent color.

## Who is signed in

The question goes to Windows on the other PC, the same way `query user` asks. Windows 10 and 11 don't answer it out of the box. To turn it on, open RDP Studio once **on the PC you connect to** and choose **This PC**. *Turn off* in the same place undoes all of it:

| Change | Why |
|---|---|
| Firewall rules for TCP 445: from the local network (private and domain networks), and from Tailscale | The question arrives there |
| `AllowRemoteRPC` = 1 | Windows answers it |
| `LocalAccountTokenFilterPolicy` = 1 (optional) | Administrator accounts that exist only on that PC count as administrators over the network. Not needed in a domain |
| A small helper that starts with every sign-in, copied to Program Files | Windows doesn't record how long someone sitting at the PC has been away, only for remote sessions. The helper answers that when asked and sleeps in between |

You need to be an administrator of the other PC, either with your Windows account or with the user name and password saved for that connection.

When it can't tell, it says so and asks you. It never takes that for nobody being there.

Disconnecting someone keeps their programs open for when they come back. Signing them out closes everything and loses unsaved work, so it is never the default.

## Good to know

- Portable: settings are in `RDPStudio.json` next to the program. Passwords are the exception: they are in Windows Credential Manager, one for each user of a PC.
- Windows itself remembers a few things about Remote Desktop connections in your user profile, such as user names and cached pictures. *Shared PC mode* turns that off.
- `.rdp` files from elsewhere can't turn on sharing of drives, cameras or the microphone by themselves. RDP Studio tells you what they asked for.
- `RDPStudio.exe -mediapc` connects to *Media PC* right away, and `-mediapc -force` without asking.

## Updates

RDP Studio looks for a new release on GitHub when it starts and shows *Update to v...* in the sidebar. Nothing is installed until you click it. The download is checked against GitHub's SHA-256 before it replaces the old version. `RDPStudio.exe --update` does it without a window.

## Building

`build.bat` uses the C# compiler included with Windows. GitHub Actions builds it, opens a real session to test it, and publishes a release on every push to `main`.

## Disclaimer

**Made by Claude, Anthropic's AI model, directed by MikeLBN.** MikeLBN decided what it should do and steered the changes; Claude wrote the code.

It is provided "as is", without warranty of any kind, express or implied, including but not limited to the warranties of merchantability, fitness for a particular purpose and noninfringement. In no event shall MikeLBN, or anyone else involved in making it, be liable for any claim, damages, loss of data or other liability arising from the software or from using it. You use it at your own risk, so keep backups of anything that matters.

It is not an official product of Anthropic or of any company whose products it works with. Names and trademarks belong to their owners.

## Dependencies

- .NET Framework 4.8 (part of Windows), including WPF and Windows Forms
- Microsoft's Remote Desktop control, `mstscax.dll` (part of Windows)
- [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) by Microsoft, MIT ([license](licenses/fluent-ui-system-icons.txt)): only the icons it uses are included

## License

[MIT](LICENSE)
