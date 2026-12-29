One PC can have two addresses: its own, and its address on Tailscale. A rule picks which one is used.

**At home over the network, elsewhere over Tailscale**

1. Click **+** next to *Categories*, or right-click a category and pick **Edit**.
2. Set **Available when** to *A rule picks the address*.
3. Next to **On**, pick your Wi-Fi, network or adapter, or type its name. Leave *PC address* next to it.
4. Leave **Otherwise** at *Tailscale address*, and save.
5. **Edit** each PC in the category: its network address goes in **PC**, and its other one in **Tailscale address**. The list shows the PCs on your tailnet.

Rules are read from the top, and the first network that fits wins. *Nothing, gray it out* means the PCs aren't available elsewhere.

When the Tailscale address is needed and Tailscale is off, RDP Studio starts it and connects it first. It tells you when Tailscale isn't installed, needs you to sign in, or doesn't connect.

- **One PC with its own rule:** under **Edit**, set **Which address** to *Its own rule*.
- **One shortcut with its own rule:** pick it under **Address** when you create the shortcut. Typed by hand: `-lan="Home"` uses the PC's own address on *Home* and Tailscale elsewhere, `-lan` always the first, `-tailscale` always the second.

Passwords and the sign-in check are the same for both addresses.
