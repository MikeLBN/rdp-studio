**Create a shortcut** in a PC's **...** menu puts one on the desktop, in the Start menu or anywhere else. It connects without opening the catalog.

You can also type the command yourself:

- `RDPStudio.exe -mediapc` connects to *Media PC*. Leave out spaces, or write `-connect "Media PC"`.
- `RDPStudio.exe -mediapc -force` connects without asking, whoever is signed in.

With a user name set in the connection, **-force** skips the questions and leaves anyone else to Windows. Without one it follows the sign-in check: whoever is using the PC is disconnected and their programs stay open, unless you set it to sign them out.

It still asks when the connection's category isn't available, for example when you aren't on that network. On another network the same address can be a different PC.

If you rename a connection, make its shortcut again.
