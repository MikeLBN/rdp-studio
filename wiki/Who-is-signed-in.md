RDP Studio asks Windows on the other PC before it connects. Windows 10 and 11 don't answer until you allow it.

## Set up a PC

Do this on the PC you connect **to**, once:

1. Open RDP Studio there.
2. Click **This PC** at the bottom left.
3. Click **Allow** and confirm Windows' question.

If your account on that PC differs from the one you use here, open **Edit** on its tile and save the user name and password. It has to be an administrator there.

What *Allow* changes, and *Turn off* undoes, is in the [readme](https://github.com/MikeLBN/rdp-studio#who-is-signed-in).

## The rules

**A connection with a user name** is about that user alone. Its tile says whether that user is signed in, and it connects without asking about anyone else. RDP Studio never disconnects others for it. When somebody else is using a PC with Windows 10 or 11, Windows itself tells you, and gives them 30 seconds to say no.

**A connection without a user name** is about the PC. Its tile shows whoever is there, and these rules decide:

![The rules](https://raw.githubusercontent.com/MikeLBN/rdp-studio/main/docs/rules.png)

They are under **Edit**, **Sign-in check** for one PC, and under **Defaults** for all of them.

| Someone is | At first |
|---|---|
| Signed in but disconnected | Connects. Nobody is interrupted |
| Away for 60 minutes or more | Disconnects them and connects |
| There more recently | Asks you |
| You, with the same user name | Continues that session here |
| Unknown, because the PC doesn't answer | Asks you |

Disconnecting keeps their programs open. Signing out closes them, and unsaved work is lost.

## It says it can't tell

- *It isn't set up to answer other PCs*, or *Its firewall doesn't let other PCs ask*: do the setup above on that PC. The firewall rule covers the local network, when Windows treats it as private, and Tailscale.
- *It doesn't let ... ask*: the account isn't an administrator there. For an account that exists only on that PC, leave *For accounts that exist only on this PC* on during the setup.
- *It didn't accept the saved user name or password*: save them again under **Edit**.
