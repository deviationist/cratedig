# Installing the Mac app

This page is for someone who was told about cratedig and wants it on their Mac. No terminal and no configuration
file are needed. It takes a few minutes, most of them on the first open.

cratedig finds music on Soulseek, a network of people sharing their collections, and downloads it. The app works
while it is open and the Mac is awake, like SoulseekQt and Nicotine+.

## What you need

- A Mac with **macOS 14 (Sonoma) or newer**. Apple silicon and Intel Macs both work, from the same download.
- A **Soulseek account**. If you have one from Nicotine+, SoulseekQt or another Soulseek app, use it. If not, the
  app makes one for you the first time you open it. It is free, and there is no website or email involved.

## Download it

1. Go to the latest release: <https://github.com/deviationist/cratedig/releases/latest>.
2. Under **Assets**, click the file that ends in `.dmg` (for example `cratedig-0.1.0.dmg`). It goes to your
   Downloads folder.

### Check the download (optional)

The release notes give the file's SHA-256, a fingerprint of its contents. To check that your copy is the same file:

1. Open **Terminal** (in Applications, in the Utilities folder).
2. Type this, with the name of the file you downloaded, and press Return:

   ```sh
   shasum -a 256 ~/Downloads/cratedig-0.1.0.dmg
   ```

3. Compare the long number it prints with the one in the release notes. If they are not the same, delete the file
   and download it again.

## Install it

1. Open the `.dmg` file (double-click it in Downloads). A window opens with cratedig and the Applications folder.
2. Drag **cratedig** onto **Applications**.
3. Eject the disk: in Finder's sidebar, click the eject button beside **cratedig**.

You can then delete the `.dmg` file.

## The first open

The first time, macOS refuses to open cratedig and says it could not check it. This is expected.

**Why:** Apple checks an app only when its maker pays for an Apple developer account and sends each version to
Apple. cratedig is signed with the project's own certificate instead, so macOS knows every version comes from the
same place, but it cannot ask Apple about it. You tell macOS once that you trust it; after that it opens like any
other app.

1. Open **Applications** and double-click **cratedig**.
2. macOS says it could not check cratedig. Close that message: on macOS 15 the button is **Done**. Do not click
   **Move to Trash**.
3. Open **System Settings** (Apple menu, top left) and click **Privacy & Security** in the sidebar.
4. Scroll down to **Security**. A line there says cratedig was blocked. Click **Open Anyway** beside it.
5. macOS asks you to confirm, and for your Mac's login password or Touch ID. Confirm, and cratedig opens.

This is needed only the first time.

## The first run

cratedig asks three things, each on its own screen.

1. **Welcome to cratedig.** Choose **I have a Soulseek account** or **I'm new to Soulseek**. If Nicotine+ is set up
   on this Mac, **Use my Nicotine+ account** is offered first. **Not Now** opens the app without signing in; you
   can sign in later in Settings.
2. **Sign in to Soulseek** or **Create your Soulseek account.**
   - Signing in: type your username and password, then click **Sign In**. Check the spelling of the username:
     Soulseek takes a name it does not know as a new account, so a misspelled name signs you in to a new, empty
     account instead of yours.
   - Creating one: choose a username (up to 30 characters, the name others see) and a password, type the password
     again, then click **Create Account**. Write the password down. Soulseek accounts have no email address, so a
     forgotten password cannot be reset.
   - If you use the same account in Nicotine+ or SoulseekQt, quit that app first. An account can be signed in
     only once at a time.
3. **Share your music.** Click **Choose Your Music Folder…** and pick the folders you want to share. Many people
   only let you download from them if you share something back. Only audio files and the cover pictures beside
   them are shared; documents, photos, playlists and hidden files stay private, and others see folder names, never
   where they are on your Mac. **Share your downloads with others on Soulseek** is on unless you turn it off. Click
   **Start Sharing**, or **Skip for Now**.

cratedig refuses folders that are clearly not music folders, such as your whole home folder, and asks first about
folders that usually hold more than music, such as Documents or Desktop.

Then the main window opens. Two more questions may come from macOS:

- Whether cratedig may access your **Downloads** folder. Click **Allow**: that is where your downloads go.
- Whether cratedig may send notifications, the first time it has something to tell you. Either answer is fine.
  You can change it later in System Settings, under **Notifications**.

### Good to know

- **Settings** is in the **cratedig** menu (or press ⌘,). It has tabs: **General**, **Account**, **Sharing**,
  **Downloads**, **Conversion** and **Network**. Applying a change restarts cratedig's connection for a moment.
- **Closing the window does not quit cratedig.** It keeps running in the menu bar, at the top right of the screen,
  so others can still download from you. Its menu there has **Open cratedig** and **Quit cratedig**. To have the
  window's close button quit it instead, turn off **Keep running in the menu bar when the window is closed** in
  Settings, **General**.
- **Finished downloads** go to the **cratedig** folder inside your Downloads folder. You can choose another folder
  in Settings, **Downloads**. A finished download has a **Show in Finder** icon in its row.

## Updates

cratedig checks GitHub for a new version about once a day: when you open it, if a day has passed since the last
check, and every day while it stays open. When there is a new version, it asks first. It never installs an update
on its own.

- **Install Update** downloads the new version, then offers to install it and open cratedig again.
- **Remind Me Later** asks again another day.
- **Skip This Version** does not ask about that version again.

To check now, choose **Check for Updates…** in the **cratedig** menu, or in the menu bar icon's menu.

An update keeps your account, shared folders, settings and downloads. If macOS ever refuses to open cratedig after
an update, follow [The first open](#the-first-open) again.

## Where cratedig keeps its files

| What | Where |
|---|---|
| The app | `/Applications/cratedig.app` |
| Settings, your Soulseek account, cratedig's database, logs and unfinished downloads | `~/Library/Application Support/cratedig` |
| Finished downloads, unless you chose another folder | `~/Downloads/cratedig` |
| The window's size and position, and when updates were last checked | `~/Library/Preferences/io.github.deviationist.cratedig.plist` |

`~` is your home folder. The `Library` folder is hidden: in Finder, choose **Go** → **Go to Folder…** and type the
path.

Your Soulseek password is kept in the settings file in `Application Support/cratedig`, which only your user
account can read.

## Removing it completely

1. Quit cratedig: **cratedig** menu → **Quit cratedig**, or the menu bar icon → **Quit cratedig**. Closing the window
   is not enough.
2. Drag **cratedig** from Applications to the Trash.
3. In Finder, choose **Go** → **Go to Folder…**, type `~/Library/Application Support/cratedig`, and move that folder
   to the Trash.
4. Do the same for `~/Library/Preferences/io.github.deviationist.cratedig.plist`.
5. If they are there, do the same for the folders named `io.github.deviationist.cratedig` in `~/Library/Caches`,
   `~/Library/WebKit` and `~/Library/HTTPStorages`. They hold the window's web page cache.
6. Your downloads stay where they are (`~/Downloads/cratedig`, or the folder you chose). Delete them only if you
   do not want them.
7. Empty the Trash.

The folders you shared are never changed by cratedig, and stay as they are.

## If something goes wrong

### There is no Open Anyway button

macOS shows it for about an hour after it refused to open the app. Open cratedig again from Applications, close
the message, and go back to **System Settings** → **Privacy & Security**.

### macOS says the app is damaged

The download is most likely incomplete. Delete the app and the `.dmg`, download it again, and
[check the download](#check-the-download-optional).

### "cratedig could not reach Soulseek"

Check that the Mac is online, then try again. A VPN or a firewall app can also block it.

### Signed out because the account signed in somewhere else

The same account is open in another Soulseek app, such as Nicotine+ or SoulseekQt, on this or another computer.
Quit it there, then click **Sign In Again** in the banner at the top of cratedig's window. **Use Another Account…**
signs in with a different one.

### The router port message

cratedig asks your router to open a port so that other people can connect to you. The menu bar icon's menu shows
how that went, and Settings, **Network**, **Connection** explains it. Whatever it says, searching and downloading
still work; fewer people can connect to you when the port is not open.

| The message says | What to do |
|---|---|
| **open** | Nothing. |
| **asking the router…** | Wait about 20 seconds. |
| **not supported by the router** | Nothing can be done in cratedig. Your router cannot open ports for apps. |
| **switched off in the router** or **the router did not answer** | If you can, open your router's settings and turn on **UPnP** or **NAT-PMP**. Then quit cratedig and open it again. |
| **behind a second router** | Your router is behind another one, such as your internet provider's. Nothing on your side can open that one. |
| **not possible through a VPN** | Your internet goes through a VPN. Some VPNs can forward a port: Settings, **Network** shows which one to forward. |
| **off** | **Open Soulseek's port on my router automatically** is turned off in Settings, **Network**. Turn it on. |

The port is chosen once, at random, between 50301 and 50399, and kept.

### Something else

The logs are in `~/Library/Application Support/cratedig/logs`. If you ask for help, say which version you have
(**cratedig** menu → **About cratedig**) and what the window or the menu bar icon's menu says.

## More about the app

- What the Mac app is and what it adds: [FORK.md](../FORK.md#the-mac-app).
- How it is built and released: [build.md](build.md#the-mac-app).
- The plan behind it, with what was decided and what is still open: [desktop-app-plan.md](desktop-app-plan.md).
