using System.Text.RegularExpressions;
using GamerCP.Models;

namespace GamerCP.Services;

/// <summary>
/// Built-in compiled catalog containing all Easy Service Optimizer v1.2 [Services_NT10.0] definitions,
/// modern Windows 10/11 (22H2–25H2) services, 3rd-party / OEM vendor services, and default feature groups.
/// </summary>
public static partial class WindowsServicesCatalog
{
    public sealed record CatalogServiceEntry(
        string ServiceName,
        string DisplayName,
        string Description,
        string Vendor,
        bool MarkedByDefault,
        ServiceStartModeOption DefaultMode,
        ServiceStartModeOption SafeMode,
        ServiceStartModeOption TweakedMode,
        ServiceStartModeOption ExtremeMode);

    [GeneratedRegex(@"_[0-9a-fA-F]{4,8}$", RegexOptions.Compiled)]
    private static partial Regex UserServiceSuffixRegex();

    public static string NormalizeBaseServiceName(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return string.Empty;
        return UserServiceSuffixRegex().Replace(serviceName.Trim(), string.Empty);
    }

    public static readonly HashSet<string> CriticalServiceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "DcomLaunch", "LSM", "SamSs", "WinDefend", "BFE", "MpsSvc",
        "EventLog", "CryptSvc", "PlugPlay", "Power", "ProfSvc", "UserManager",
        "Schedule", "Dhcp", "Dnscache", "nsi", "AudioSrv", "AudioEndpointBuilder",
        "BrokerInfrastructure", "CoreMessagingRegistrar", "SystemEventsBroker",
        "StateRepository", "Appinfo", "TrustedInstaller", "Winmgmt", "RpcEptMapper",
        "SecurityHealthService", "Sense", "WdNisSvc", "MDCoreSvc"
    };

    private static CatalogServiceEntry E(
        string name, string display, string desc, string vendor,
        bool marked, int def, int safe, int tweaked, int extreme)
        => new(
            name, display, desc, vendor, marked,
            (ServiceStartModeOption)def,
            (ServiceStartModeOption)safe,
            (ServiceStartModeOption)tweaked,
            (ServiceStartModeOption)extreme);

    public static readonly IReadOnlyList<CatalogServiceEntry> DefaultCatalog = new[]
    {
        // ==================== ESO v1.2 [Services_NT10.0] COMPLETE BUILT-IN SET (111 SERVICES) ====================
        E("DellTechHub", "Dell TechHub", "Dell support & telemetry hub service.", "Dell", true, 2, 4, 4, 4),
        E("DellClientManagementService", "Dell Client Management Service", "Dell hardware updates and client diagnostics.", "Dell", true, 2, 4, 4, 4),
        E("iphlpsvc", "IP Helper", "Tunnel connectivity over IPv6 (6to4, ISATAP, Port Proxy, Teredo).", "Windows", true, 2, 2, 2, 4),
        E("WlanSvc", "WLAN AutoConfig", "Configures, connects to, and manages wireless Wi-Fi adapters.", "Windows", true, 2, 2, 3, 3),
        E("AdobeARMservice", "Adobe Acrobat Update Service", "Background updater for Adobe Acrobat and Reader.", "Adobe", true, 4, 4, 4, 4),
        E("Apple Mobile Device Service", "Apple Mobile Device Service", "USB communication interface for iPhone, iPad, and iPod.", "Apple", true, 2, 4, 4, 4),
        E("edgeupdate", "Microsoft Edge Update Service (edgeupdate)", "Keeps Microsoft Edge browser automatically updated.", "Microsoft", true, 3, 4, 4, 4),
        E("GalaxyCommunication", "Samsung Galaxy / GOG Galaxy Communication", "Background communication daemon for Galaxy suite.", "3rd-Party", true, 3, 4, 4, 4),
        E("icssvc", "Windows Mobile Hotspot Service", "Shares cellular/Ethernet internet connection via Wi-Fi hotspot.", "Windows", true, 3, 4, 4, 4),
        E("MapsBroker", "Downloaded Maps Manager", "Background access to offline downloaded Windows Maps.", "Windows", true, 2, 4, 4, 4),
        E("MicrosoftEdgeElevationService", "Microsoft Edge Elevation Service", "Updater COM elevation helper for Microsoft Edge.", "Microsoft", true, 3, 4, 4, 4),
        E("MSiSCSI", "Microsoft iSCSI Initiator Service", "Manages IP-based storage sessions to remote iSCSI targets.", "Windows", true, 3, 4, 4, 4),
        E("NetTcpPortSharing", "Net.Tcp Port Sharing Service", "Enables sharing of TCP ports across multiple WCF processes.", "Windows", true, 4, 4, 4, 4),
        E("PhoneSvc", "Phone Service", "Manages telephony state and call integration on the device.", "Windows", true, 3, 4, 4, 4),
        E("RemoteAccess", "Routing and Remote Access", "Provides routing services to LAN/WAN networks.", "Windows", true, 4, 4, 4, 4),
        E("RemoteRegistry", "Remote Registry", "Allows remote users to modify Windows Registry settings.", "Windows", true, 4, 4, 4, 4),
        E("RetailDemo", "Retail Demo Service", "Controls store retail demo display mode.", "Windows", true, 3, 4, 4, 4),
        E("ScDeviceEnum", "Smart Card Device Enumeration Service", "Creates software device nodes for smart card readers.", "Windows", true, 3, 4, 4, 4),
        E("SCPolicySvc", "Smart Card Removal Policy", "Locks desktop on physical smart card removal.", "Windows", true, 3, 4, 4, 4),
        E("SEMgrSvc", "Payments and NFC/SE Manager", "Manages NFC tap payments and Secure Elements.", "Windows", true, 3, 4, 4, 4),
        E("SensrSvc", "Sensor Monitoring Service", "Monitors ambient light and orientation sensors for screen brightness.", "Windows", true, 3, 4, 4, 4),
        E("SharedAccess", "Internet Connection Sharing (ICS)", "Provides NAT, addressing and name resolution for shared LAN.", "Windows", true, 3, 4, 4, 4),
        E("SmsRouter", "Microsoft Windows SMS Router Service", "Routes SMS messages to registered cellular messaging clients.", "Windows", true, 3, 4, 4, 4),
        E("SNMPTRAP", "SNMP Trap", "Receives trap messages generated by local or remote SNMP agents.", "Windows", true, 3, 4, 4, 4),
        E("ssh-agent", "OpenSSH Authentication Agent", "Key agent holding private keys used for SSH public-key auth.", "Windows", true, 4, 4, 4, 4),
        E("vmicguestinterface", "Hyper-V Guest Service Interface", "Host-to-guest file copy and interaction interface for Hyper-V.", "Microsoft", true, 3, 4, 4, 4),
        E("vmicheartbeat", "Hyper-V Heartbeat Service", "Monitors VM health by reporting regular heartbeats to Hyper-V host.", "Microsoft", true, 3, 4, 4, 4),
        E("vmickvpexchange", "Hyper-V Data Exchange Service", "Exchanges metadata pairs between guest OS and Hyper-V host.", "Microsoft", true, 3, 4, 4, 4),
        E("vmicrdv", "Hyper-V Remote Desktop Virtualization Service", "RemoteFX / Enhanced Session virtualization channel for Hyper-V.", "Microsoft", true, 3, 4, 4, 4),
        E("vmicshutdown", "Hyper-V Guest Shutdown Service", "Allows clean shutdown of virtual machine from Hyper-V host.", "Microsoft", true, 3, 4, 4, 4),
        E("vmictimesync", "Hyper-V Time Synchronization Service", "Synchronizes guest clock with Hyper-V virtualization host.", "Microsoft", true, 3, 4, 4, 4),
        E("vmicvmsession", "Hyper-V PowerShell Direct Service", "Provides PowerShell Direct session transport inside Hyper-V VMs.", "Microsoft", true, 3, 4, 4, 4),
        E("vmicvss", "Hyper-V Volume Shadow Copy Requestor", "Coordinates live Volume Shadow Copy snapshots from Hyper-V host.", "Microsoft", true, 3, 4, 4, 4),
        E("WinRM", "Windows Remote Management (WS-Management)", "Implements WS-Management protocol for remote administration.", "Windows", true, 3, 4, 4, 4),
        E("wisvc", "Windows Insider Service", "Infrastructure support for Windows Insider Program builds.", "Windows", true, 3, 4, 4, 4),
        E("WMPNetworkSvc", "Windows Media Player Network Sharing", "Shares Windows Media Player libraries over UPnP/DLNA network.", "Windows", true, 3, 4, 4, 4),
        E("workfolderssvc", "Work Folders", "Synchronizes corporate files between PC and enterprise file servers.", "Windows", true, 3, 4, 4, 4),
        E("WpcMonSvc", "Parental Controls", "Enforces Microsoft Family Safety screen time and web restrictions.", "Windows", true, 3, 4, 4, 4),
        E("WSearch", "Windows Search", "Provides content indexing, property caching and search results.", "Windows", true, 3, 4, 4, 4),
        E("XblAuthManager", "Xbox Live Auth Manager", "Authenticates and manages Xbox Live account tokens.", "Xbox / Gaming", true, 3, 4, 4, 4),
        E("XblGameSave", "Xbox Live Game Save", "Syncs Xbox Live / Game Pass saves to Microsoft cloud.", "Xbox / Gaming", true, 3, 4, 4, 4),
        E("XboxNetApiSvc", "Xbox Live Networking Service", "Supports multiplayer Teredo/IPSec connectivity for Xbox titles.", "Xbox / Gaming", true, 3, 4, 4, 4),
        E("XtuService", "Intel(R) Extreme Tuning Utility Service", "Hardware monitoring & overclocking daemon for Intel XTU.", "Intel", true, 3, 4, 4, 4),
        E("AppVClient", "Microsoft App-V Client", "Manages virtualized enterprise App-V application packages.", "Windows", true, 4, 4, 4, 4),
        E("CaptureService_b0d0f", "CaptureService (Per-User Game/Screen Capture)", "Optional screen capture & Game Bar recording per-user service.", "Windows", true, 3, 4, 4, 4),
        E("CscService", "Offline Files", "Maintains offline network share cache and synchronization.", "Windows", true, 3, 4, 4, 4),
        E("EasyAntiCheat", "EasyAntiCheat", "Game security & anti-cheat runtime service.", "Anti-Cheat", true, 3, 4, 4, 4),
        E("Fax", "Fax", "Enables sending and receiving faxes using fax hardware/network.", "Windows", true, 3, 4, 4, 4),
        E("irmon", "Infrared Monitor Service", "Monitors infrared transceiver devices (legacy hardware).", "Windows", true, 3, 4, 4, 4),
        E("OneSyncSvc_b0d0f", "Sync Host (OneSyncSvc)", "Synchronizes Mail, Contacts, Calendar, and user profile state.", "Windows", true, 3, 4, 4, 4),
        E("PeerDistSvc", "BranchCache", "Caches network content from peers on local corporate subnets.", "Windows", true, 3, 4, 4, 4),
        E("UevAgentService", "User Experience Virtualization Service", "Synchronizes roaming Windows & Office settings across domains.", "Windows", true, 4, 4, 4, 4),
        E("BTAGService", "Bluetooth Audio Gateway Service", "Supports Hands-Free Profile (HFP) for Bluetooth headsets.", "Bluetooth", true, 3, 3, 4, 4),
        E("BthAvctpSvc", "AVCTP Service", "Audio/Video Control Transport Protocol for Bluetooth AVRCP buttons.", "Bluetooth", true, 3, 3, 4, 4),
        E("bthserv", "Bluetooth Support Service", "Supports discovery and association of Bluetooth wireless devices.", "Bluetooth", true, 3, 3, 4, 4),
        E("camsvc", "Capability Access Manager Service", "Controls UWP app permissions for Camera, Mic, and Location.", "Windows", true, 3, 3, 3, 3),
        E("DeviceAssociationService", "Device Association Service", "Enables pairing between Windows and wired or wireless devices.", "Windows", true, 3, 3, 3, 3),
        E("DeviceInstall", "Device Install Service", "Coordinates hardware driver installation and PnP setup.", "Windows", true, 3, 3, 3, 3),
        E("DevQueryBroker", "DevQuery Background Discovery Broker", "Allows UWP/WinRT apps to discover attached peripherals.", "Windows", true, 3, 3, 3, 3),
        E("HvHost", "HV Host Service", "Interface for Hyper-V host performance counters and state.", "Microsoft", true, 3, 3, 4, 4),
        E("KeyIso", "CNG Key Isolation", "Isolates private cryptographic keys in LSA for security.", "Windows", true, 3, 3, 3, 3),
        E("lfsvc", "Geolocation Service", "Monitors current geographical location and geofences.", "Windows", true, 3, 3, 4, 4),
        E("SensorService", "Sensor Service", "Manages accelerometer, gyroscope, and proximity sensors.", "Windows", true, 3, 3, 4, 4),
        E("VaultSvc", "Credential Manager", "Stores and retrieves Windows Web/Generic user credentials.", "Windows", true, 3, 3, 3, 3),
        E("WdiSystemHost", "Diagnostic System Host", "Hosts local diagnostics requiring LocalSystem privileges.", "Windows", true, 3, 3, 3, 3),
        E("ALG", "Application Layer Gateway Service", "Provides support for third-party ICS protocol plug-ins.", "Windows", true, 3, 3, 4, 4),
        E("AppIDSvc", "Application Identity", "Determines and verifies application identity (AppLocker).", "Windows", true, 3, 3, 3, 3),
        E("AppReadiness", "App Readiness", "Prepares Microsoft Store/UWP apps on first user sign-in.", "Windows", true, 3, 3, 3, 3),
        E("AxInstSV", "ActiveX Installer (AxInstSV)", "Provides UAC validation for installing ActiveX controls.", "Windows", true, 3, 3, 3, 3),
        E("battlenet_helpersvc", "Blizzard Battle.net Helper Service", "Assists Blizzard Battle.net agent updates and privileges.", "Gaming", true, 3, 3, 4, 4),
        E("BcastDVRUserService", "GameDVR & Broadcast User Service", "Handles Xbox Game Bar background DVR recording & screenshots.", "Xbox / Gaming", true, 3, 3, 3, 3),
        E("BDESVC", "BitLocker Drive Encryption Service", "Manages BitLocker full-disk volume encryption and auto-unlock.", "Windows", true, 3, 3, 3, 3),
        E("BluetoothUserService", "Bluetooth User Support Service", "Supports per-user Bluetooth features and Swift Pair.", "Bluetooth", true, 3, 3, 3, 3),
        E("CertPropSvc", "Certificate Propagation", "Copies certificates from smart cards into user certificate store.", "Windows", true, 3, 3, 4, 4),
        E("ClipSVC", "Client License Service (ClipSVC)", "Provides licensing infrastructure for Microsoft Store apps & games.", "Windows", true, 3, 3, 3, 3),
        E("COMSysApp", "COM+ System Application", "Manages configuration and tracking of COM+ components.", "Windows", true, 3, 3, 3, 3),
        E("DevicePickerUserSvc", "DevicePicker", "Manages Miracast/Cast/DLNA picker dialogs for UWP apps.", "Windows", true, 3, 3, 3, 3),
        E("DevicesFlowUserSvc", "DevicesFlow", "Allows Cortana/UWP apps to pair with wireless radios.", "Windows", true, 3, 3, 3, 3),
        E("diagsvc", "Diagnostic Execution Service", "Executes automated Windows troubleshooting actions.", "Windows", true, 3, 3, 3, 3),
        E("DmEnrollmentSvc", "Device Management Enrollment Service", "Handles MDM/Intune enterprise enrollment workflows.", "Windows", true, 3, 3, 3, 3),
        E("DsmSVC", "Device Setup Manager", "Downloads device metadata, icons and apps from Windows Update.", "Windows", true, 3, 3, 3, 3),
        E("DsSvc", "Data Sharing Service", "Provides data brokering between UWP applications.", "Windows", true, 3, 3, 3, 3),
        E("EapHost", "Extensible Authentication Protocol", "Provides EAP authentication for 802.1X Wi-Fi and VPN.", "Windows", true, 3, 3, 3, 3),
        E("EFS", "Encrypting File System (EFS)", "Provides NTFS per-file symmetric encryption technology.", "Windows", true, 3, 3, 3, 3),
        E("embeddedmode", "Embedded Mode", "Enables kiosk/embedded application lifecycle behaviors.", "Windows", true, 3, 3, 3, 3),
        E("EntAppSvc", "Enterprise App Management Service", "Manages sideloaded enterprise line-of-business apps.", "Windows", true, 3, 3, 3, 3),
        E("EpicOnlineServices", "Epic Online Services", "Cross-platform friends, achievements, and EOS overlay helper.", "Gaming", true, 3, 3, 4, 4),
        E("fdPHost", "Function Discovery Provider Host", "Hosts UPnP, SSDP and WSD network device discovery providers.", "Windows", true, 3, 3, 3, 3),
        E("FDResPub", "Function Discovery Resource Publication", "Publishes this PC and its shared resources on the local LAN.", "Windows", true, 3, 3, 3, 3),
        E("fhsvc", "File History Service", "Protects personal libraries by backing up versions via File History.", "Windows", true, 3, 3, 3, 3),
        E("FrameServer", "Windows Camera Frame Server", "Multiplexes webcam video frames across multiple client apps.", "Windows", true, 3, 3, 4, 4),
        E("GraphicsPerfSvc", "GraphicsPerfSvc", "Tracks DirectX graphics driver performance telemetry.", "Windows", true, 3, 3, 3, 3),
        E("IpxlatCfgSvc", "IP Translation Configuration Service", "Configures IPv4-to-IPv6 translation on cellular/WWAN links.", "Windows", true, 3, 3, 4, 4),
        E("MSDTC", "Distributed Transaction Coordinator", "Coordinates transactions spanning multiple databases/resource managers.", "Windows", true, 3, 3, 3, 3),
        E("NaturalAuthentication", "Natural Authentication", "Supports proximity unlock and Dynamic Lock with paired devices.", "Windows", true, 3, 3, 4, 4),
        E("NcdAutoSetup", "Network Connected Devices Auto-Setup", "Automatically sets up network printers and DLNA media receivers.", "Windows", true, 3, 3, 4, 4),
        E("Netlogon", "Netlogon", "Maintains Active Directory domain secure channel (unneeded on Home PCs).", "Windows", true, 3, 3, 4, 4),
        E("PimIndexMaintenanceSvc", "Contact Data", "Indexes contact data for Windows Mail and People apps.", "Windows", true, 3, 3, 3, 3),
        E("RpcLocator", "Remote Procedure Call (RPC) Locator", "Legacy Windows NT name service locator for RPC clients.", "Windows", true, 3, 3, 4, 4),
        E("SCardSvr", "Smart Card", "Manages physical smart card readers attached to this computer.", "Windows", true, 3, 3, 4, 4),
        E("SensorDataService", "Sensor Data Service", "Delivers hardware sensor telemetry to Universal Windows apps.", "Windows", true, 3, 3, 4, 4),
        E("SessionEnv", "Remote Desktop Configuration", "Manages Remote Desktop session configuration and redirection.", "Remote Desktop", true, 3, 3, 4, 4),
        E("TermService", "Remote Desktop Services", "Allows users to connect interactively to a remote PC via RDP.", "Remote Desktop", true, 3, 3, 4, 4),
        E("UmRdpService", "Remote Desktop Services UserMode Port Redirector", "Redirects printers, drives and serial ports in RDP sessions.", "Remote Desktop", true, 3, 3, 4, 4),
        E("wbengine", "Block Level Backup Engine Service", "Used by Windows Backup and Recovery to restore system images.", "Windows", true, 3, 3, 3, 3),
        E("wcncsvc", "Windows Connect Now - Config Registrar", "Implements Wi-Fi Protected Setup (WPS) configuration registrar.", "Windows", true, 3, 3, 4, 4),
        E("WdiServiceHost", "Diagnostic Service Host", "Hosts Windows Diagnostics running in LocalService context.", "Windows", true, 3, 3, 3, 3),
        E("WebClient", "WebClient", "Enables Windows programs to access WebDAV internet files.", "Windows", true, 3, 3, 4, 4),
        E("WwanSvc", "WWAN AutoConfig", "Manages mobile broadband GSM/LTE data cards and eSIM modems.", "Windows", true, 3, 3, 4, 4),
        E("AJRouter", "AllJoyn Router Service", "Routes IoT AllJoyn messages on local networks.", "Windows", true, 3, 3, 4, 4),
        E("AppMgmt", "Application Management", "Processes Group Policy enterprise software installations.", "Windows", true, 3, 3, 4, 4),

        // ==================== MODERN WINDOWS 10 / 11 (22H2–25H2) ADDITIONS ====================
        E("wuauserv", "Windows Update", "Downloads and installs Windows OS, security, and driver updates.", "Windows Update", false, 3, 3, 3, 4),
        E("UsoSvc", "Update Orchestrator Service", "Coordinates active hours, update scans, downloads, and reboots.", "Windows Update", false, 2, 3, 3, 4),
        E("WaaSMedicSvc", "Windows Update Medic Service", "Repairs and resets Windows Update components if disabled/damaged.", "Windows Update", false, 3, 3, 4, 4),
        E("DoSvc", "Delivery Optimization", "Downloads updates via P2P sharing and Microsoft CDN.", "Windows Update", true, 5, 3, 4, 4),
        E("BITS", "Background Intelligent Transfer Service", "Transfers files asynchronously in the background using idle bandwidth.", "Windows Update", false, 5, 3, 3, 4),
        E("DiagTrack", "Connected User Experiences and Telemetry", "Collects and transmits Windows diagnostic telemetry to Microsoft.", "Telemetry", true, 2, 4, 4, 4),
        E("dmwappushservice", "WAP Push Message Routing Service", "Routes WAP/telemetry push messages for Windows feedback & MDM.", "Telemetry", true, 3, 4, 4, 4),
        E("SysMain", "SysMain (Superfetch)", "Preloads frequently used apps into RAM (often unnecessary on fast NVMe SSDs).", "Windows", true, 2, 2, 4, 4),
        E("Spooler", "Print Spooler", "Spools documents to local, network, and Microsoft Print to PDF printers.", "Printing", false, 2, 2, 3, 4),
        E("PrintNotify", "Printer Extensions and Notifications", "Supports custom printer dialog boxes and toner/paper alerts.", "Printing", false, 3, 3, 4, 4),
        E("PrintWorkflowUserSvc", "PrintWorkflow (Per-User)", "Handles modern UWP print workflow extension apps.", "Printing", true, 3, 3, 4, 4),
        E("WbioSrvc", "Windows Biometric Service", "Supports Windows Hello fingerprint readers and biometric logins.", "Windows", false, 3, 3, 3, 4),
        E("WpnService", "Windows Push Notifications System Service", "Delivers toast notifications, live tiles and WNS push messages.", "Windows", false, 2, 2, 3, 4),
        E("WpnUserService", "Windows Push Notifications User Service", "Per-user Action Center and Windows notification platform host.", "Windows", false, 2, 2, 3, 4),
        E("CDPSvc", "Connected Devices Platform Service", "Supports Nearby Share, Phone Link and Cross-Device Experiences.", "Windows", true, 5, 3, 4, 4),
        E("CDPUserSvc", "Connected Devices Platform User Service", "Per-user handler for Phone Link, Cross-Device Resume & Clipboard Sync.", "Windows", true, 5, 3, 4, 4),
        E("WerSvc", "Windows Error Reporting Service", "Generates crash dumps and uploads error reports to Microsoft.", "Telemetry", true, 3, 4, 4, 4),
        E("PcaSvc", "Program Compatibility Assistant Service", "Monitors legacy installers and offers compatibility mitigations.", "Windows", true, 3, 3, 4, 4),
        E("DPS", "Diagnostic Policy Service", "Enables problem detection, troubleshooting, and automated diagnostics.", "Windows", false, 2, 2, 4, 4),
        E("TrkWks", "Distributed Link Tracking Client", "Maintains links between NTFS files across LAN volumes.", "Windows", true, 2, 4, 4, 4),
        E("SSDPSRV", "SSDP Discovery", "Discovers UPnP/DLNA smart TVs, consoles and media renderers on LAN.", "Network", true, 3, 3, 4, 4),
        E("upnphost", "UPnP Device Host", "Allows local Windows PC to host UPnP devices on home networks.", "Network", true, 3, 3, 4, 4),
        E("WalletService", "WalletService", "Legacy Microsoft Wallet storage service (deprecated in Win 11).", "Windows", true, 3, 4, 4, 4),
        E("InventorySvc", "Inventory and Compatibility Appraisal", "Collects app telemetry & inventory for Windows feature upgrades.", "Telemetry", true, 3, 4, 4, 4),
        E("autotimesvc", "Cellular Time", "Syncs system clock over WWAN cellular network time (NITZ).", "Windows", true, 3, 4, 4, 4),
        E("MessagingService", "MessagingService (Per-User)", "Supports SMS text messaging & MMS sync across connected phones.", "Windows", true, 3, 4, 4, 4),
        E("UnistoreSvc", "User Data Storage", "Handles storage indexing for built-in Mail, Contacts & Calendar.", "Windows", true, 3, 3, 4, 4),
        E("UserDataSvc", "User Data Access", "Provides structured access to Mail, Calendar and Contacts apps.", "Windows", true, 3, 3, 4, 4),
        E("GameInputSvc", "GameInput Service", "Windows 11 23H2–25H2 unified gamepad, mouse & keyboard low-latency API.", "Xbox / Gaming", false, 3, 3, 3, 3),
        E("XboxGipSvc", "Xbox Accessory Management Service", "Manages firmware and wireless dongle support for Xbox controllers.", "Xbox / Gaming", true, 3, 3, 3, 4),
        E("edgeupdatem", "Microsoft Edge Update Service (edgeupdatem)", "Scheduled on-demand updater for Microsoft Edge.", "Microsoft", true, 3, 4, 4, 4),
        E("GoogleChromeElevationService", "Google Chrome Elevation Service", "Updater COM elevation helper for Google Chrome.", "Google", true, 3, 4, 4, 4),
        E("gupdate", "Google Update Service (gupdate)", "Keeps Chrome and Google software automatically updated.", "Google", true, 5, 4, 4, 4),
        E("gupdatem", "Google Update Service (gupdatem)", "Scheduled secondary updater for Google products.", "Google", true, 3, 4, 4, 4),
        E("SDRSVC", "Windows Backup", "Provides Windows 7-style File and System Image backup/restore.", "Windows", true, 3, 3, 4, 4),
        E("defragsvc", "Optimize Drives", "Maintains disk defragmentation (HDD) and TRIM optimization (SSD).", "Windows", false, 3, 3, 3, 4),
        E("StiSvc", "Windows Image Acquisition (WIA)", "Provides image acquisition from USB/network document scanners.", "Printing", false, 3, 3, 3, 4),
        E("WPDBusEnum", "Portable Device Enumerator Service", "Enforces Group Policy and media sync on MTP/PTP phones & SD cards.", "Windows", true, 3, 3, 4, 4),
        E("FontCache", "Windows Font Cache Service", "Caches font glyph rasterization for faster app startup.", "Windows", false, 2, 2, 3, 4),
        E("Wecsvc", "Windows Event Collector", "Collects remote Windows event logs pushed over WS-Management.", "Windows", true, 3, 4, 4, 4),
        E("Themes", "Themes", "Provides Windows visual themes, dark mode and DWM composition styles.", "Windows", false, 2, 2, 2, 2),
        E("W32Time", "Windows Time", "Synchronizes date and time with NTP time servers.", "Windows", false, 3, 3, 3, 4),
        E("lmhosts", "TCP/IP NetBIOS Helper", "Supports NetBIOS over TCP/IP (NetBT) and local LMHOSTS lookup.", "Network", true, 3, 3, 4, 4),
        E("TroubleshootingSvc", "Recommended Troubleshooting Service", "Downloads automated Microsoft troubleshooting fixes.", "Telemetry", true, 3, 4, 4, 4),

        // ==================== 3RD-PARTY / OEM / GPU / GAMING VENDORS ====================
        E("NVDisplay.ContainerLocalSystem", "NVIDIA Display Container LS", "Core NVIDIA driver container (required for NVIDIA Control Panel).", "NVIDIA", false, 2, 2, 2, 2),
        E("NvContainerLocalSystem", "NVIDIA LocalSystem Container", "Hosts NVIDIA GeForce Experience / NVIDIA App telemetry & ShadowPlay.", "NVIDIA", true, 2, 3, 4, 4),
        E("NVWMI", "NVIDIA WMI Provider", "NVIDIA enterprise WMI instrumentation & display management provider.", "NVIDIA", true, 3, 4, 4, 4),
        E("AMD External Events Utility", "AMD External Events Utility", "Handles AMD Radeon hotkey, FreeSync, and display orientation events.", "AMD", false, 2, 2, 2, 3),
        E("AMD Crash Defender Service", "AMD Crash Defender Service", "Monitors Radeon GPU TDR hangs & telemetry crash recovery.", "AMD", true, 2, 3, 4, 4),
        E("IntelAudioService", "Intel(R) Smart Sound / Audio Service", "Handles Intel SST / Dolby audio DSP enhancements on supported laptops.", "Intel", false, 2, 2, 2, 3),
        E("jhi_service", "Intel(R) Dynamic Application Loader Host", "Intel ME host interface for Dynamic Application Loader applets.", "Intel", true, 5, 3, 4, 4),
        E("WMIRegistrationService", "Intel(R) Management Engine WMI Provider", "Exposes Intel AMT / ME telemetry via WMI.", "Intel", true, 2, 3, 4, 4),
        E("RstMwService", "Intel(R) Optane Memory & Storage Middleware", "Middleware daemon for Intel RST Optane storage management.", "Intel", false, 2, 2, 3, 4),
        E("LenovoVantageService", "Lenovo Vantage Service", "Background telemetry, updates & battery thresholds for Lenovo PCs.", "Lenovo", true, 2, 3, 4, 4),
        E("ImControllerService", "Lenovo System Interface Foundation", "Lenovo Vantage hardware abstraction & diagnostics daemon.", "Lenovo", true, 2, 3, 4, 4),
        E("LitSvc", "Lenovo Intelligent Thermal Solution", "Manages dynamic fan/power thermal profiles on Lenovo ThinkPad/Legion.", "Lenovo", false, 2, 2, 3, 4),
        E("ArmouryCrateService", "ASUS Armoury Crate Service", "RGB, fan curve & ROG hardware telemetry service.", "ASUS", true, 2, 3, 4, 4),
        E("AsusAppService", "ASUS App Service", "Manages MyASUS / Armoury Crate companion utilities.", "ASUS", true, 2, 3, 4, 4),
        E("ASUSOptimization", "ASUS Optimization", "Handles ASUS Fn hotkeys, battery health charging & Splendid display.", "ASUS", false, 2, 2, 3, 4),
        E("AsusUpdateCheck", "ASUS Update Check", "Checks for ASUS BIOS and driver updates in background.", "ASUS", true, 3, 4, 4, 4),
        E("ROG Live Service", "ASUS ROG Live Service", "Maintains Aura Sync RGB profiles and ROG peripheral downloads.", "ASUS", true, 2, 3, 4, 4),
        E("SupportAssistAgent", "Dell SupportAssist", "Automated Dell hardware diagnostics, alerts & telemetry agent.", "Dell", true, 2, 4, 4, 4),
        E("DellDataVault", "Dell Data Vault", "Collects Dell system sensor and telemetry logs continuously.", "Dell", true, 2, 4, 4, 4),
        E("HPAppHelperCap", "HP App Helper HSA Service", "HP Support Assistant & hardware app helper.", "HP", true, 2, 3, 4, 4),
        E("HPDiagsCap", "HP Diagnostics HSA Service", "HP background hardware diagnostics collector.", "HP", true, 2, 3, 4, 4),
        E("HPSysInfoCap", "HP System Info HSA Service", "Collects HP PC model & hardware telemetry.", "HP", true, 2, 3, 4, 4),
        E("HPNetworkCap", "HP Network HSA Service", "HP network boost / OMEN gaming network telemetry.", "HP", true, 2, 3, 4, 4),
        E("MSI_Center_Service", "MSI Center Service", "Hosts MSI Center modules, Mystic Light RGB & performance modes.", "MSI", true, 2, 3, 4, 4),
        E("MSI_Central_Service", "MSI Central Service", "MSI motherboard/laptop utility and update coordinator.", "MSI", true, 2, 3, 4, 4),
        E("Razer Game Manager Service", "Razer Game Manager Service", "Detects game launches for Razer Synapse & Cortex profile switching.", "Razer", true, 2, 3, 4, 4),
        E("Razer Synapse Service", "Razer Synapse Service", "Core peripheral driver & cloud profile daemon for Razer mice/keyboards.", "Razer", true, 2, 3, 4, 4),
        E("Razer Chroma SDK Service", "Razer Chroma SDK Service", "Game lighting sync engine for Razer Chroma peripherals.", "Razer", true, 2, 3, 4, 4),
        E("LGHUBUpdaterService", "Logitech LGHUB Updater Service", "Manages background updates and device service for Logitech G HUB.", "Logitech", true, 2, 3, 4, 4),
        E("CorsairService", "Corsair Service", "Manages Corsair iCUE cooling, fans, RGB and peripherals.", "Corsair", true, 2, 3, 4, 4),
        E("Steam Client Service", "Steam Client Service", "Installs/updates game prerequisites and VAC helper on demand.", "Gaming", true, 3, 3, 3, 4),
        E("EasyAntiCheat_EOS", "Easy Anti-Cheat (Epic Online Services)", "Kernel anti-cheat bootstrap service for modern EAC titles.", "Anti-Cheat", false, 3, 3, 3, 4),
        E("BEService", "BattlEye Service", "Anti-cheat service required while playing BattlEye-protected games.", "Anti-Cheat", false, 3, 3, 3, 4),
        E("vgc", "Riot Vanguard User-Mode Service", "Required by Valorant / League of Legends while playing (restart if stopped).", "Anti-Cheat", false, 3, 3, 3, 4),
        E("EABackgroundService", "EA Background Service", "Keeps EA App games updated and handles DRM authentication.", "Gaming", true, 3, 4, 4, 4),
        E("NahimicService", "Nahimic / SteelSeries Audio APO Service", "Virtual surround audio & microphone noise cancellation service.", "Audio", true, 2, 3, 4, 4)
    };

    private static readonly Dictionary<string, CatalogServiceEntry> CatalogByBaseName = BuildLookup();

    private static Dictionary<string, CatalogServiceEntry> BuildLookup()
    {
        var dict = new Dictionary<string, CatalogServiceEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in DefaultCatalog)
        {
            dict.TryAdd(entry.ServiceName, entry);
            string normalized = NormalizeBaseServiceName(entry.ServiceName);
            dict.TryAdd(normalized, entry);
        }
        return dict;
    }

    public static CatalogServiceEntry? FindEntry(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return null;
        if (CatalogByBaseName.TryGetValue(serviceName, out var exact)) return exact;
        string normalized = NormalizeBaseServiceName(serviceName);
        return CatalogByBaseName.TryGetValue(normalized, out var byBase) ? byBase : null;
    }

    public static string InferVendorTag(string serviceName, string displayName, string binaryPath)
    {
        var entry = FindEntry(serviceName);
        if (entry != null) return entry.Vendor;

        string hay = $"{serviceName} {displayName} {binaryPath}".ToLowerInvariant();
        if (hay.Contains("nvidia") || hay.Contains("nvcontainer") || hay.Contains("nvdisplay")) return "NVIDIA";
        if (hay.Contains("amd") || hay.Contains("radeon") || hay.Contains("atie")) return "AMD";
        if (hay.Contains("intel") || hay.Contains("igfx") || hay.Contains("rstmw") || hay.Contains("xtu")) return "Intel";
        if (hay.Contains("lenovo") || hay.Contains("imcontroller")) return "Lenovo";
        if (hay.Contains("asus") || hay.Contains("armoury") || hay.Contains("rog ")) return "ASUS";
        if (hay.Contains("dell") || hay.Contains("alienware") || hay.Contains("supportassist")) return "Dell";
        if (hay.Contains("hewlett") || hay.Contains("\\hp") || hay.Contains("hpapp") || hay.Contains("omen")) return "HP";
        if (hay.Contains("msi_") || hay.Contains("micro-star")) return "MSI";
        if (hay.Contains("razer") || hay.Contains("chroma")) return "Razer";
        if (hay.Contains("logitech") || hay.Contains("lghub") || hay.Contains("logi_")) return "Logitech";
        if (hay.Contains("corsair") || hay.Contains("icue")) return "Corsair";
        if (hay.Contains("steelseries")) return "SteelSeries";
        if (hay.Contains("realtek") || hay.Contains("nahimic") || hay.Contains("dolby")) return "Audio";
        if (hay.Contains("adobe")) return "Adobe";
        if (hay.Contains("google") || hay.Contains("chrome") || hay.Contains("gupdate")) return "Google";
        if (hay.Contains("xbox") || hay.Contains("xbl") || hay.Contains("gameinput")) return "Xbox / Gaming";
        if (hay.Contains("steam") || hay.Contains("epic") || hay.Contains("battle.net") || hay.Contains("ea ")) return "Gaming";
        if (hay.Contains("easyanticheat") || hay.Contains("battleye") || hay.Contains("vgc") || hay.Contains("vanguard")) return "Anti-Cheat";
        if (hay.Contains("edgeupdate") || hay.Contains("onedrive") || hay.Contains("vmware") || hay.Contains("vmic")) return "Microsoft";
        return "Windows";
    }

    public static List<ServiceCustomGroup> CreateDefaultBuiltInGroups() => new()
    {
        new ServiceCustomGroup
        {
            Id = "builtin-xbox",
            Name = "🎮 Xbox & Game Bar",
            Description = "Xbox Live Auth, Game Save, Networking, Controller & Game Bar DVR",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Manual,
            ServiceNames = new() { "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc", "BcastDVRUserService", "CaptureService" }
        },
        new ServiceCustomGroup
        {
            Id = "builtin-print",
            Name = "🖨 Print & Scan",
            Description = "Print Spooler, Printer Notifications, Print Workflow, WIA & Fax",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Automatic,
            ServiceNames = new() { "Spooler", "PrintNotify", "PrintWorkflowUserSvc", "StiSvc", "Fax" }
        },
        new ServiceCustomGroup
        {
            Id = "builtin-bt",
            Name = "📶 Bluetooth Stack",
            Description = "Bluetooth Support, Audio Gateway (HFP), AVCTP & Per-User Swift Pair",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Manual,
            ServiceNames = new() { "bthserv", "BTAGService", "BthAvctpSvc", "BluetoothUserService" }
        },
        new ServiceCustomGroup
        {
            Id = "builtin-wu",
            Name = "🛡 Windows Update Suite",
            Description = "Windows Update, Orchestrator, Update Medic, Delivery Optimization & BITS",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Manual,
            ServiceNames = new() { "wuauserv", "UsoSvc", "WaaSMedicSvc", "DoSvc", "BITS" }
        },
        new ServiceCustomGroup
        {
            Id = "builtin-telemetry",
            Name = "📡 Telemetry & Diagnostics",
            Description = "Connected User Experiences, WAP Push, WER, App Inventory & Diagnostic Policy",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Disabled,
            ServiceNames = new() { "DiagTrack", "dmwappushservice", "WerSvc", "InventorySvc", "TroubleshootingSvc", "PcaSvc" }
        },
        new ServiceCustomGroup
        {
            Id = "builtin-rdp",
            Name = "🖥 Remote Desktop & Admin",
            Description = "Remote Desktop Services, RDP Config/Redirector, Remote Registry & WinRM",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Manual,
            ServiceNames = new() { "TermService", "SessionEnv", "UmRdpService", "RemoteRegistry", "WinRM", "RemoteAccess" }
        },
        new ServiceCustomGroup
        {
            Id = "builtin-hyperv",
            Name = "📦 Hyper-V Guest Tools",
            Description = "Hyper-V IC integration services (Heartbeat, KVP, TimeSync, Shutdown, VSS)",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Manual,
            ServiceNames = new() { "HvHost", "vmicguestinterface", "vmicheartbeat", "vmickvpexchange", "vmicrdv", "vmicshutdown", "vmictimesync", "vmicvmsession", "vmicvss" }
        },
        new ServiceCustomGroup
        {
            Id = "builtin-bitlocker",
            Name = "🔐 BitLocker & EFS Crypto",
            Description = "BitLocker Drive Encryption, Encrypting File System & Smart Cards",
            IsBuiltIn = true,
            EnableMode = ServiceStartModeOption.Manual,
            ServiceNames = new() { "BDESVC", "EFS", "SCardSvr", "ScDeviceEnum", "SCPolicySvc" }
        }
    };
}
