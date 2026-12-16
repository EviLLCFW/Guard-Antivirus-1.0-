# 🛡️ Guard Antivirus

![Version](https://img.shields.io/badge/Version-1.0-blue)
![Platform](https://img.shields.io/badge/Platform-Windows%20x64-0078D6)
![Framework](https://img.shields.io/badge/.NET-10.0-purple)
![Language](https://img.shields.io/badge/Language-C%23-green)

**Guard Antivirus** is an independently developed Windows security, system monitoring, privacy and performance management application. It combines Microsoft Defender integration with advanced security utilities and system management features in a modern interface.

# 📋 Features

## 🛡️ Antivirus & Security
- Microsoft Defender integration
- Quick scans
- Full system scans
- Custom file and folder scans
- Real-time protection status
- Antivirus signature updates
- Threat detection overview
- Quarantine overview
- Protection history
- Scan history
- Security status dashboard
- Security score and history
- Windows Firewall status
- Ransomware protection status
- Controlled Folder Access
- Antivirus exclusion management via Windows Security
- Security change notifications

## 🔍 VirusTotal Integration
- VirusTotal API support
- SHA-256 hash lookup
- File submission for analysis
- Multi-engine antivirus results
- Detailed threat reports
- Individual antivirus engine results
- Antivirus engine result comparison
- Malicious and suspicious detection statistics
- Locally stored VirusTotal history
- Domain analysis
- API error handling

## 📁 Advanced File Analysis
- SHA-256 checksum calculation
- File information
- File size and type information
- Digital signature verification
- Certificate information
- Publisher information
- File version information
- File integrity verification
- File change detection
- Integrity comparison reports

## 🤖 Automation & Monitoring
- Scheduled quick scans
- Scheduled full scans
- USB device detection
- Removable drive scanning
- Download folder monitoring
- Automatic file scanning
- Selected folder monitoring
- File modification alerts
- Potential ransomware activity alerts in monitored folders
- Security configuration change detection
- Network activity notifications
- Startup entry change detection
- System tray notifications

## 🌐 Web Security
- Manual phishing link analysis
- Suspicious URL indicators
- Domain analysis
- International domain warnings
- IP-based URL warnings
- Suspicious subdomain detection
- VirusTotal domain lookup
- Browser extension permission analysis

### Supported Browsers
- Google Chrome
- Microsoft Edge
- Mozilla Firefox
- Brave

Browser extension analysis uses local extension manifests without reading browsing history or cookies.

## 📡 Network Monitoring
- Active network connection overview
- Network activity monitoring
- Network traffic statistics
- Upload and download speed monitoring
- Application-related network information
- Network activity alerts

## 💻 System Management
- Running process overview
- Startup application overview
- Installed software overview
- Device driver information
- Driver signature status
- Driver age indicators
- Windows Update information
- Pending restart detection
- System diagnostics
- System repair utilities
- Windows System File Checker (SFC)
- Windows DISM integration

## 🧹 System Cleanup
- Temporary file analysis
- Browser cache analysis
- Storage cleanup
- Selective file cleanup
- Recycle Bin integration
- Confirmation before moving files
- Browser cookies and password preservation

## 📊 Hardware & Performance
- CPU information
- CPU usage monitoring
- RAM information
- RAM usage monitoring
- Storage information
- Drive health information
- Hardware sensor information
- Temperature monitoring
- Network usage monitoring
- Live performance graphs
- System benchmarks

Hardware sensor readings require a compatible monitoring provider.

## 🎮 Gaming Mode
- Automatic game detection
- Fullscreen game detection
- Individual game profiles
- Automatic Gaming Mode
- CPU and RAM monitoring
- FPS monitoring
- Hardware temperature monitoring
- Gaming performance statistics
- Performance history during gaming
- RivaTuner Statistics Server integration

FPS monitoring requires an active and compatible RTSS installation.

## 🔐 Guard Vault
A private encrypted storage area for sensitive files and credentials.

- AES-256-GCM encryption
- Master password protection
- Secure file storage
- Password storage
- Credential management
- Encrypted file imports
- File integrity verification
- Verified file export
- Automatic clipboard clearing
- Local vault storage

**Important:** Vault data cannot be recovered without the master password.

## 💾 Guard Recovery
- File and folder backups
- File recovery
- SHA-256 backup verification
- Backup integrity checks
- Non-destructive file restoration
- Windows Restore Point integration

Guard Recovery backups are not encrypted.

## 📅 Guard Timeline
- Centralized security event history
- Scan events
- Threat notifications
- Network activity events
- File monitoring events
- Security configuration changes
- Locally stored event history
- Up to 250 recent events

## 🤖 Guard Assistant
- Security event explanations
- Microsoft Defender detection explanations
- VirusTotal report explanations
- Security recommendations
- Error explanations
- Suggested troubleshooting steps

## 🔏 Windows Privacy
- Windows privacy settings overview
- Camera permission overview
- Microphone permission overview
- Application permission overview
- Browser extension permission analysis
- Clipboard change notifications
- Security configuration monitoring

Guard's clipboard activity monitor does not read or store clipboard contents.

## 🎨 Interface & Customization
- Modern graphical interface
- Customizable dashboard
- Custom interface colors
- Live system statistics
- Centralized notification panel
- System tray integration
- Language selection
- Optional version update notifications

# 🌍 Supported Languages

| Language | Availability |
|---|---|
| 🇬🇧 English | Available |
| 🇩🇪 German | Available |
| 🇫🇷 French | Available |
| 🇪🇸 Spanish | Available |
| 🇮🇹 Italian | Available |
| 🇹🇷 Turkish | Available |
| 🇵🇱 Polish | Available |

Some detailed messages may appear in English when using additional languages.

# ⚙️ Technical Information

| Information | Details |
|---|---|
| Product | Guard Antivirus |
| Version | 1.0 |
| Developer | EviLLCFW |
| Platform | Windows x64 |
| Programming Language | C# |
| Framework | .NET 10.0 |
| Interface | WPF |
| Encryption | AES-256-GCM |
| Hash Algorithm | SHA-256 |
| Antivirus Engine | Microsoft Defender |
| External API | VirusTotal |

# 📦 Application Files

- `Guard.exe` — Application launcher
- `Guard.dll` — Main application assembly

# 📥 Installation

1. Download the latest release from the GitHub Releases section.
2. Extract all application files into the same folder.
3. Ensure the required .NET runtime is installed.
4. Launch `Guard.exe`.
5. Grant administrator privileges when required by specific features.
6. Configure your VirusTotal API key if you want to use online file analysis.

# 🔌 Optional Dependencies

| Dependency | Purpose |
|---|---|
| Microsoft Defender | Antivirus scanning and threat detection |
| VirusTotal API Key | Online file and domain analysis |
| RivaTuner Statistics Server | FPS monitoring |
| LibreHardwareMonitor | Hardware sensor monitoring |
| OpenHardwareMonitor | Alternative hardware sensor provider |

# ⚠️ Disclaimer

Guard Antivirus is an independent security and system management application. It relies on Microsoft Defender for local antivirus scanning and threat detection and does not provide its own standalone antivirus engine.

No security application can guarantee complete protection against every threat.

Certain features require administrator privileges, external services or additional software. VirusTotal submissions may share files with an external service. Do not upload confidential files.

# 👨‍💻 Developer

**EviLLCFW**

© 2026 EviLLCFW. All rights reserved.
