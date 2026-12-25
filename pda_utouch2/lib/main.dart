import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

final HttpClient _sharedLanHttpClient = HttpClient()
  ..connectionTimeout = const Duration(seconds: 4)
  ..idleTimeout = const Duration(seconds: 30)
  ..maxConnectionsPerHost = 6;

void _syncServerIpControllers(
  String url,
  TextEditingController hostCtrl,
  TextEditingController portCtrl,
) {
  final trimmed = url.trim();
  if (trimmed.isEmpty) {
    hostCtrl.text = '';
    return;
  }
  try {
    final uri = Uri.parse(trimmed);
    if (uri.host.isNotEmpty) {
      hostCtrl.text = uri.host;
      portCtrl.text = (uri.hasPort ? uri.port : 3000).toString();
    }
  } catch (_) {}
}

String _buildServerApiUrl(String rawHost, String rawPort) {
  final hostInput = rawHost.trim();
  final portInput = rawPort.trim().isEmpty ? '3000' : rawPort.trim();
  if (hostInput.isEmpty) return '';
  if (hostInput.startsWith('http://') || hostInput.startsWith('https://')) {
    final clean = hostInput.endsWith('/') ? hostInput.substring(0, hostInput.length - 1) : hostInput;
    return clean.endsWith('/api/v1') ? clean : '$clean/api/v1';
  }
  if (hostInput.contains(':')) return 'http://$hostInput/api/v1';
  return 'http://$hostInput:$portInput/api/v1';
}

void main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await SystemChrome.setPreferredOrientations([DeviceOrientation.portraitUp]);
  SystemChrome.setSystemUIOverlayStyle(
    const SystemUiOverlayStyle(
      statusBarColor: AppTokens.headerBg,
      statusBarIconBrightness: Brightness.light,
      systemNavigationBarColor: AppTokens.surface,
      systemNavigationBarIconBrightness: Brightness.dark,
    ),
  );
  runApp(const Utouch2WmsApp());
}

class AppTokens {
  static const Color headerBg = Color(0xFF0E1B33);
  static const Color headerSurface = Color(0xFF1E3258);
  static const Color primary = Color(0xFF1D4ED8);
  static const Color primaryDark = Color(0xFF1E3A8A);
  static const Color primaryLight = Color(0xFFDBEAFE);
  static const Color background = Color(0xFFE8EEF5);
  static const Color surface = Color(0xFFFFFFFF);
  static const Color surfaceHeader = Color(0xFFF1F5F9);
  static const Color border = Color(0xFFCBD5E1);
  static const Color inputBorder = Color(0xFF94A3B8);
  static const Color textMain = Color(0xFF0F172A);
  static const Color textSecondary = Color(0xFF1E293B);
  static const Color textHint = Color(0xFF475569);
  static const Color navInactive = Color(0xFF334155);
  static const Color disabledBg = Color(0xFFCBD5E1);
  static const Color disabledFg = Color(0xFF334155);
  static const Color success = Color(0xFF15803D);
  static const Color successLight = Color(0xFFDCFCE7);
  static const Color successBorder = Color(0xFF86EFAC);
  static const Color warning = Color(0xFFB45309);
  static const Color warningLight = Color(0xFFFEF3C7);
  static const Color warningBorder = Color(0xFFFCD34D);
  static const Color danger = Color(0xFFB91C1C);
  static const Color dangerLight = Color(0xFFFEE2E2);
  static const Color dangerBorder = Color(0xFFFCA5A5);
}

class OnlineLicenseClient {
  static const String baseUrl = 'https://nhatminh.tech/api/v1';
  static const String defaultProductCode = 'WMS_DESKTOP';
  static const String appVersion = '1.0.0';
  static final HttpClient _licenseHttpClient = HttpClient()
    ..connectionTimeout = const Duration(seconds: 8)
    ..idleTimeout = const Duration(seconds: 30)
    ..maxConnectionsPerHost = 4;

  static Future<Map<String, dynamic>> postJson(
    String path,
    Map<String, dynamic> body, {
    Duration timeout = const Duration(seconds: 12),
  }) async {
    final req = await _licenseHttpClient.postUrl(Uri.parse('$baseUrl$path'));
    req.headers.contentType = ContentType.json;
    req.write(jsonEncode(body));
    final resp = await req.close().timeout(timeout);
    final rawBody = await resp.transform(utf8.decoder).join();
    final decoded = rawBody.trim().isEmpty ? <String, dynamic>{} : jsonDecode(rawBody);
    if (decoded is Map<String, dynamic>) {
      return {'_httpStatus': resp.statusCode, ...decoded};
    }
    if (decoded is Map) {
      return {'_httpStatus': resp.statusCode, ...Map<String, dynamic>.from(decoded)};
    }
    return {'_httpStatus': resp.statusCode, 'valid': false, 'message': 'Phản hồi không hợp lệ'};
  }

  static Future<Map<String, dynamic>> activateByKey({
    required String licenseKey,
    required String machineId,
    String machineName = '',
    String osInfo = '',
    String productCode = defaultProductCode,
  }) {
    final body = <String, dynamic>{
      'licenseKey': licenseKey.trim(),
      'machineId': machineId.trim(),
      'appVersion': appVersion,
      'productCode': productCode,
    };
    if (machineName.trim().isNotEmpty) body['machineName'] = machineName.trim();
    if (osInfo.trim().isNotEmpty) body['osInfo'] = osInfo.trim();
    return postJson('/license/activate', body);
  }

  static Future<Map<String, dynamic>> verify({
    required String licenseKey,
    required String machineId,
    String productCode = defaultProductCode,
  }) {
    return postJson('/license/verify', {
      'licenseKey': licenseKey.trim(),
      'machineId': machineId.trim(),
      'appVersion': appVersion,
      'productCode': productCode,
    });
  }

  static Future<Map<String, dynamic>> deactivate({
    required String licenseKey,
    required String machineId,
  }) {
    return postJson('/license/deactivate', {
      'licenseKey': licenseKey.trim(),
      'machineId': machineId.trim(),
    });
  }

  static Future<Map<String, dynamic>> activateByMachine({
    required String machineId,
    String machineName = '',
    String osInfo = '',
    String productCode = defaultProductCode,
  }) {
    final body = <String, dynamic>{
      'machineId': machineId.trim(),
      'appVersion': appVersion,
      'productCode': productCode,
    };
    if (machineName.trim().isNotEmpty) body['machineName'] = machineName.trim();
    if (osInfo.trim().isNotEmpty) body['osInfo'] = osInfo.trim();
    return postJson('/license/activate-by-machine', body);
  }

  static Future<Map<String, dynamic>> waitActivation({
    required String machineId,
    String machineName = '',
    String osInfo = '',
    String productCode = defaultProductCode,
    int timeoutMs = 25000,
  }) {
    final body = <String, dynamic>{
      'machineId': machineId.trim(),
      'appVersion': appVersion,
      'productCode': productCode,
      'timeoutMs': timeoutMs,
    };
    if (machineName.trim().isNotEmpty) body['machineName'] = machineName.trim();
    if (osInfo.trim().isNotEmpty) body['osInfo'] = osInfo.trim();
    return postJson(
      '/license/wait-activation',
      body,
      timeout: Duration(milliseconds: timeoutMs + 10000),
    );
  }

  static Future<bool> checkHealth() async {
    try {
      final req = await _licenseHttpClient.getUrl(Uri.parse('$baseUrl/health'));
      final resp = await req.close().timeout(const Duration(seconds: 6));
      await resp.drain<void>();
      return resp.statusCode == 200;
    } catch (_) {
      return false;
    }
  }

  static String _pickStr(List<Map<String, dynamic>> sources, List<String> keys) {
    for (final src in sources) {
      for (final k in keys) {
        final rawVal = src[k];
        if (rawVal is String) {
          final v = rawVal.trim();
          if (v.isNotEmpty && v != 'null') return v;
        }
      }
    }
    return '';
  }

  static Map<String, dynamic> parseResult(
    Map<String, dynamic> raw, {
    required String machineId,
    String fallbackLicenseKey = '',
  }) {
    final ok = (raw['valid'] == true || raw['success'] == true || raw['ok'] == true) && raw['valid'] != false;
    final sources = <Map<String, dynamic>>[raw];
    if (raw['data'] is Map) {
      sources.add(Map<String, dynamic>.from(raw['data'] as Map));
    }
    if (raw['license'] is Map) {
      sources.add(Map<String, dynamic>.from(raw['license'] as Map));
    }
    if (raw['certificate'] is Map) {
      sources.add(Map<String, dynamic>.from(raw['certificate'] as Map));
    }
    for (final src in List<Map<String, dynamic>>.from(sources)) {
      if (src['license'] is Map) {
        sources.add(Map<String, dynamic>.from(src['license'] as Map));
      }
      if (src['certificate'] is Map) {
        sources.add(Map<String, dynamic>.from(src['certificate'] as Map));
      }
    }

    final certB64 = _pickStr(sources, [
      'certificateB64',
      'licenseB64',
      'license_b64',
      'content_b64',
      'certificate',
      'signedCertificate',
      'offlineCertificate',
    ]);
    var licKey = _pickStr(sources, ['licenseKey', 'license_key', 'key', 'licenseId', 'license_id']);
    if (licKey.isEmpty) licKey = fallbackLicenseKey.trim();
    final customer = _pickStr(sources, ['customer', 'customerName', 'customer_name', 'ownerName']);
    var expireDate = _pickStr(sources, ['expireDate', 'expiresAt', 'expires_at', 'expiryDate', 'expiry_date', 'validUntil']);
    if (expireDate.length >= 10) {
      expireDate = expireDate.substring(0, 10);
    }
    var productCode = _pickStr(sources, ['productCode', 'product_code', 'deviceType']);
    if (productCode.isEmpty) productCode = defaultProductCode;
    final issuedAtUtc = _pickStr(sources, ['issuedAtUtc', 'issued_at_utc', 'createdAt']);
    final offlineUntilUtc = _pickStr(sources, ['offlineUntilUtc', 'offline_until_utc']);
    final signature = _pickStr(sources, ['signature']);
    final certMachineId = _pickStr(sources, ['machineId', 'machine_id']);
    var offlineGraceDays = 7;
    for (final src in sources) {
      final rawDays = src['offlineGraceDays'] ?? src['offline_grace_days'];
      if (rawDays is int && rawDays > 0) {
        offlineGraceDays = rawDays;
        break;
      }
      if (rawDays is String) {
        final parsedDays = int.tryParse(rawDays.trim());
        if (parsedDays != null && parsedDays > 0) {
          offlineGraceDays = parsedDays;
          break;
        }
      }
    }

    return {
      'ok': ok,
      'code': (raw['code'] ?? '').toString(),
      'message': (raw['message'] ?? '').toString(),
      'payload': {
        'licenseKey': licKey,
        'customer': customer,
        'productCode': productCode,
        'machineId': (certMachineId.isNotEmpty ? certMachineId : machineId).trim().toUpperCase(),
        'expireDate': expireDate,
        'issuedAtUtc': issuedAtUtc,
        'offlineUntilUtc': offlineUntilUtc,
        'offlineGraceDays': offlineGraceDays,
        'signature': signature,
        'certificateB64': certB64,
      },
    };
  }
}

class Utouch2WmsApp extends StatefulWidget {
  final Map<String, dynamic>? initialAccount;
  const Utouch2WmsApp({super.key, this.initialAccount});

  @override
  State<Utouch2WmsApp> createState() => _Utouch2WmsAppState();
}

class _Utouch2WmsAppState extends State<Utouch2WmsApp> {
  static const MethodChannel _triggerChannel = MethodChannel('com.kholocal.pda/trigger');
  final GlobalKey<NavigatorState> _navigatorKey = GlobalKey<NavigatorState>();
  Map<String, dynamic>? _account;
  Map<String, dynamic> _licenseInfo = const {'code': -1, 'deviceId': ''};
  String _serverUrl = '';
  bool _ready = false;
  bool _updateChecked = false;

  @override
  void initState() {
    super.initState();
    _account = widget.initialAccount;
    _restoreSession();
    _checkAppUpdate();
  }

  List<int>? _parseSemver(String raw) {
    final clean = raw.trim().replaceFirst(RegExp(r'^[vV]'), '').split('-').first;
    final parts = clean.split('.').map((p) => int.tryParse(p) ?? -1).toList();
    if (parts.length < 2 || parts[0] < 0 || parts[1] < 0) return null;
    return [parts[0], parts[1], parts.length >= 3 && parts[2] >= 0 ? parts[2] : 0];
  }

  bool _isNewerVersion(String remote, String current) {
    final r = _parseSemver(remote);
    final c = _parseSemver(current);
    if (r == null || c == null) return false;
    if (r[0] != c[0]) return r[0] > c[0];
    if (r[1] != c[1]) return r[1] > c[1];
    return r[2] > c[2];
  }

  Future<void> _checkAppUpdate() async {
    if (_updateChecked || Platform.environment.containsKey('FLUTTER_TEST')) return;
    _updateChecked = true;
    try {
      await Future.delayed(const Duration(seconds: 3));
      final curVerRaw = await _triggerChannel.invokeMethod('getAppVersion');
      final curVer = (curVerRaw?.toString() ?? '1.0.0').trim();
      final client = HttpClient()..connectionTimeout = const Duration(seconds: 8);
      try {
        final req = await client.getUrl(
          Uri.parse('https://api.github.com/repos/mntdeptrai/WMS-EAM_print/releases/latest'),
        );
        req.headers.set('Accept', 'application/vnd.github+json');
        req.headers.set('User-Agent', 'WMS-EAM-PDA-Updater');
        final resp = await req.close().timeout(const Duration(seconds: 10));
        if (resp.statusCode != 200) return;
        final body = await resp.transform(utf8.decoder).join();
        final data = jsonDecode(body);
        if (data is! Map) return;
        final tag = (data['tag_name']?.toString() ?? '').trim();
        if (tag.isEmpty || !_isNewerVersion(tag, curVer)) return;
        final assets = data['assets'];
        String apkUrl = '';
        if (assets is List) {
          for (final a in assets) {
            if (a is Map && (a['name']?.toString() ?? '').toLowerCase().endsWith('.apk')) {
              apkUrl = (a['browser_download_url']?.toString() ?? '').trim();
              break;
            }
          }
        }
        if (!apkUrl.startsWith('https://') || !mounted) return;
        final navCtx = _navigatorKey.currentContext;
        if (navCtx == null) return;
        showDialog<void>(
          context: navCtx,
          builder: (ctx) {
            bool downloading = false;
            return StatefulBuilder(
              builder: (ctx2, setDlg) => AlertDialog(
                title: Text('Có bản cập nhật $tag'),
                content: Text(
                  downloading
                      ? 'Đang tải gói cài đặt APK...'
                      : 'Phiên bản hiện tại: v$curVer. Bạn có muốn tải và cập nhật tự động ngay không?',
                ),
                actions: downloading
                    ? const []
                    : [
                        TextButton(
                          onPressed: () => Navigator.of(ctx2).pop(),
                          child: const Text('Để sau'),
                        ),
                        ElevatedButton(
                          onPressed: () async {
                            setDlg(() => downloading = true);
                            await _triggerChannel.invokeMethod('downloadAndInstallApk', {'url': apkUrl});
                            if (ctx2.mounted) Navigator.of(ctx2).pop();
                          },
                          child: const Text('Cập nhật ngay'),
                        ),
                      ],
              ),
            );
          },
        );
      } finally {
        client.close();
      }
    } catch (_) {}
  }

  Future<void> _restoreSession() async {
    if (Platform.environment.containsKey('FLUTTER_TEST')) {
      _licenseInfo = const {'code': 0, 'deviceId': 'TEST'};
      if (mounted) setState(() => _ready = true);
      return;
    }
    String machineName = '';
    String osInfo = '';
    try {
      final lic = await _triggerChannel.invokeMethod('getLicenseStatus');
      if (lic is Map) {
        _licenseInfo = Map<String, dynamic>.from(lic);
      }
      final info = await _triggerChannel.invokeMethod('getDeviceInfo');
      if (info is Map && mounted) {
        machineName = (info['model']?.toString() ?? '').trim();
        final osRel = (info['osRelease']?.toString() ?? info['sdkInt']?.toString() ?? '').trim();
        if (osRel.isNotEmpty) osInfo = 'Android $osRel';
        final savedUrl = (info['serverUrl']?.toString() ?? '').trim();
        if (savedUrl.isNotEmpty) {
          _serverUrl = savedUrl;
        }
        if ((_licenseInfo['deviceId']?.toString() ?? '').isEmpty) {
          _licenseInfo = {
            ..._licenseInfo,
            'deviceId': info['deviceLicenseId']?.toString() ?? '',
          };
        }
        final rawSession = info['userSession']?.toString();
        if (rawSession != null && rawSession.isNotEmpty) {
          final decoded = jsonDecode(rawSession);
          if (decoded is Map<String, dynamic> && decoded['id'] != null) {
            _account = decoded;
          }
        }
      }
    } catch (_) {}
    if (mounted) {
      setState(() => _ready = true);
      unawaited(_syncOnlineLicenseInBackground(machineName, osInfo));
    }
  }

  Future<void> _syncOnlineLicenseInBackground(String machineName, String osInfo) async {
    final deviceId = (_licenseInfo['deviceId']?.toString() ?? '').trim();
    if (deviceId.isEmpty) return;
    final currentCode = _licenseInfo['code'] as int? ?? -1;
    final currentKey = (_licenseInfo['licenseKey']?.toString() ?? _licenseInfo['licenseId']?.toString() ?? '').trim();
    try {
      if (currentCode == 0 && currentKey.isNotEmpty) {
        final raw = await OnlineLicenseClient.verify(licenseKey: currentKey, machineId: deviceId);
        final parsed = OnlineLicenseClient.parseResult(raw, machineId: deviceId, fallbackLicenseKey: currentKey);
        if (parsed['ok'] == true) {
          final saved = await _triggerChannel.invokeMethod('saveOnlineLicense', parsed['payload']);
          if (saved is Map && (saved['code'] as int? ?? -1) == 0 && mounted) {
            setState(() => _licenseInfo = Map<String, dynamic>.from(saved));
          }
          return;
        }
        final errCode = (parsed['code'] ?? '').toString().toUpperCase();
        const invalidCodes = {
          'EXPIRED',
          'REVOKED',
          'SUSPENDED',
          'DEACTIVATED',
          'NOT_ACTIVATED',
          'INVALID_KEY',
          'MACHINE_MISMATCH',
        };
        if (invalidCodes.contains(errCode)) {
          await _triggerChannel.invokeMethod('clearLicense');
          if (mounted) {
            setState(() => _licenseInfo = {'code': -1, 'deviceId': deviceId});
          }
        }
      } else if (currentCode != 0) {
        final raw = await OnlineLicenseClient.activateByMachine(
          machineId: deviceId,
          machineName: machineName,
          osInfo: osInfo,
        );
        final parsed = OnlineLicenseClient.parseResult(raw, machineId: deviceId);
        if (parsed['ok'] == true) {
          final saved = await _triggerChannel.invokeMethod('saveOnlineLicense', parsed['payload']);
          if (saved is Map && (saved['code'] as int? ?? -1) == 0 && mounted) {
            setState(() => _licenseInfo = Map<String, dynamic>.from(saved));
          }
        }
      }
    } catch (_) {}
  }

  void _onLicenseActivated(Map<String, dynamic> licInfo, String newServerUrl) {
    setState(() {
      _licenseInfo = licInfo;
      if (newServerUrl.isNotEmpty) {
        _serverUrl = newServerUrl;
      }
    });
  }

  void _onLoginSuccess(Map<String, dynamic> account) {
    setState(() => _account = account);
  }

  void _onLogout() async {
    try {
      await _triggerChannel.invokeMethod('clearUserSession');
    } catch (_) {}
    if (mounted) {
      setState(() => _account = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      navigatorKey: _navigatorKey,
      title: 'WMS UTouch 2',
      debugShowCheckedModeBanner: false,
      builder: (context, child) {
        final mq = MediaQuery.of(context);
        return MediaQuery(
          data: mq.copyWith(textScaler: const TextScaler.linear(1.0)),
          child: child ?? const SizedBox.shrink(),
        );
      },
      theme: ThemeData(
        useMaterial3: true,
        scaffoldBackgroundColor: AppTokens.background,
        canvasColor: AppTokens.surface,
        colorScheme: ColorScheme.fromSeed(
          seedColor: AppTokens.primary,
          primary: AppTokens.primary,
          surface: AppTokens.surface,
          onSurface: AppTokens.textMain,
        ),
        dividerColor: AppTokens.border,
        inputDecorationTheme: InputDecorationTheme(
          filled: true,
          fillColor: AppTokens.surface,
          labelStyle: const TextStyle(
            fontSize: 13.5,
            fontWeight: FontWeight.w700,
            color: AppTokens.textSecondary,
          ),
          hintStyle: const TextStyle(
            fontSize: 14,
            fontWeight: FontWeight.w500,
            color: AppTokens.textHint,
          ),
          enabledBorder: OutlineInputBorder(
            borderRadius: BorderRadius.circular(8),
            borderSide: const BorderSide(color: AppTokens.inputBorder, width: 1.4),
          ),
          focusedBorder: OutlineInputBorder(
            borderRadius: BorderRadius.circular(8),
            borderSide: const BorderSide(color: AppTokens.primary, width: 2),
          ),
        ),
      ),
      home: !_ready
          ? const Scaffold(
              backgroundColor: AppTokens.background,
              body: Center(
                child: CircularProgressIndicator(color: AppTokens.primary),
              ),
            )
          : ((_licenseInfo['code'] as int? ?? -1) != 0
              ? LicenseActivationScreen(
                  initialServerUrl: _serverUrl,
                  licenseStatus: _licenseInfo,
                  onActivated: _onLicenseActivated,
                )
              : (_account != null
                  ? MainPdaScreen(
                      account: _account,
                      onLogout: _onLogout,
                      initialServerUrl: _serverUrl,
                      licenseInfo: _licenseInfo,
                      onLicenseUpdated: (lic) => setState(() => _licenseInfo = lic),
                    )
                  : LoginPdaScreen(
                      initialServerUrl: _serverUrl,
                      onLoginSuccess: _onLoginSuccess,
                    ))),
    );
  }
}

class LicenseActivationScreen extends StatefulWidget {
  final String initialServerUrl;
  final Map<String, dynamic> licenseStatus;
  final void Function(Map<String, dynamic> licInfo, String serverUrl) onActivated;

  const LicenseActivationScreen({
    super.key,
    required this.initialServerUrl,
    required this.licenseStatus,
    required this.onActivated,
  });

  @override
  State<LicenseActivationScreen> createState() => _LicenseActivationScreenState();
}

class _LicenseActivationScreenState extends State<LicenseActivationScreen> {
  static const MethodChannel _triggerChannel = MethodChannel('com.kholocal.pda/trigger');
  final TextEditingController _licenseKeyCtrl = TextEditingController();
  final TextEditingController _keyCtrl = TextEditingController();
  bool _busy = false;
  bool _waitingActivation = false;
  String _errorMsg = '';
  String _machineName = '';
  String _osInfo = '';

  @override
  void initState() {
    super.initState();
    final existingKey = (widget.licenseStatus['licenseKey']?.toString() ?? widget.licenseStatus['licenseId']?.toString() ?? '').trim();
    if (existingKey.isNotEmpty) {
      _licenseKeyCtrl.text = existingKey;
    }
    _loadDeviceMeta();
  }

  Future<void> _loadDeviceMeta() async {
    try {
      final info = await _triggerChannel.invokeMethod('getDeviceInfo');
      if (info is Map && mounted) {
        _machineName = (info['model']?.toString() ?? '').trim();
        final osRel = (info['osRelease']?.toString() ?? info['sdkInt']?.toString() ?? '').trim();
        _osInfo = osRel.isNotEmpty ? 'Android $osRel' : '';
      }
    } catch (_) {}
  }

  @override
  void dispose() {
    _waitingActivation = false;
    _licenseKeyCtrl.dispose();
    _keyCtrl.dispose();
    super.dispose();
  }

  Future<void> _activateManual() async {
    final b64 = _keyCtrl.text.trim();
    if (b64.isEmpty) {
      setState(() => _errorMsg = 'Vui lòng dán mã license (Base64) trước khi kích hoạt.');
      return;
    }
    setState(() {
      _busy = true;
      _errorMsg = '';
    });
    try {
      final res = await _triggerChannel.invokeMethod('activateLicenseBase64', {'licenseB64': b64});
      if (res is Map) {
        final code = res['code'] as int? ?? -1;
        if (code == 0) {
          if (mounted) widget.onActivated(Map<String, dynamic>.from(res), '');
          return;
        }
        if (code == 1) {
          setState(() => _errorMsg = 'License đã hết hạn (${res['expireDate'] ?? ''}).');
        } else if (code == 2) {
          setState(() => _errorMsg = 'License không khớp với mã máy PDA này (${res['machineId'] ?? ''}).');
        } else {
          setState(() => _errorMsg = 'Mã license không hợp lệ hoặc bị sai chữ ký.');
        }
      }
    } catch (e) {
      setState(() => _errorMsg = 'Lỗi kiểm tra license: $e');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<bool> _applyOnlinePayload(Map<String, dynamic> payload) async {
    final res = await _triggerChannel.invokeMethod('saveOnlineLicense', payload);
    if (res is Map) {
      final code = res['code'] as int? ?? -1;
      if (code == 0) {
        if (mounted) widget.onActivated(Map<String, dynamic>.from(res), '');
        return true;
      }
      if (code == 1) {
        setState(() => _errorMsg = 'License đã hết hạn (${res['expireDate'] ?? ''}).');
      } else if (code == 2) {
        setState(() => _errorMsg = 'License không khớp với mã máy PDA này (${res['machineId'] ?? ''}).');
      } else {
        setState(() => _errorMsg = 'Không thể lưu thông tin license trả về từ máy chủ.');
      }
    }
    return false;
  }

  Future<void> _activateByMachine() async {
    if (_busy) return;
    final deviceId = widget.licenseStatus['deviceId']?.toString() ?? '';
    if (deviceId.isEmpty) return;
    setState(() {
      _busy = true;
      _errorMsg = '';
    });
    try {
      final raw = await OnlineLicenseClient.activateByMachine(
        machineId: deviceId,
        machineName: _machineName,
        osInfo: _osInfo,
      );
      final parsed = OnlineLicenseClient.parseResult(raw, machineId: deviceId);
      if (parsed['ok'] == true) {
        await _applyOnlinePayload(Map<String, dynamic>.from(parsed['payload'] as Map));
        return;
      }
      final msg = (parsed['message'] ?? '').toString().trim();
      setState(() => _errorMsg = msg.isNotEmpty ? msg : 'Máy chưa được cấp bản quyền trên nhatminh.tech.');
    } catch (e) {
      setState(() => _errorMsg = 'Không kết nối được tới nhatminh.tech ($e)');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _toggleWaitActivation() async {
    if (_waitingActivation) {
      setState(() => _waitingActivation = false);
      return;
    }
    if (_busy) return;
    final deviceId = widget.licenseStatus['deviceId']?.toString() ?? '';
    if (deviceId.isEmpty) return;
    setState(() {
      _waitingActivation = true;
      _errorMsg = '';
    });
    while (mounted && _waitingActivation) {
      try {
        final raw = await OnlineLicenseClient.waitActivation(
          machineId: deviceId,
          machineName: _machineName,
          osInfo: _osInfo,
          timeoutMs: 25000,
        );
        if (!mounted || !_waitingActivation) break;
        final parsed = OnlineLicenseClient.parseResult(raw, machineId: deviceId);
        if (parsed['ok'] == true) {
          setState(() => _waitingActivation = false);
          await _applyOnlinePayload(Map<String, dynamic>.from(parsed['payload'] as Map));
          return;
        }
        final code = (parsed['code'] ?? '').toString().toUpperCase();
        if (code == 'TIMEOUT' || code == 'PENDING' || code == 'WAITING') {
          continue;
        }
        final msg = (parsed['message'] ?? '').toString().trim();
        setState(() {
          _waitingActivation = false;
          _errorMsg = msg.isNotEmpty ? msg : 'Chờ kích hoạt thất bại ($code).';
        });
        return;
      } catch (e) {
        if (mounted) {
          setState(() {
            _waitingActivation = false;
            _errorMsg = 'Lỗi kết nối khi chờ kích hoạt ($e)';
          });
        }
        return;
      }
    }
  }

  Future<void> _activateByKey() async {
    if (_busy) return;
    final licKey = _licenseKeyCtrl.text.trim();
    if (licKey.isEmpty) {
      setState(() => _errorMsg = 'Vui lòng nhập License Key (VD: WMS-XXXX-...).');
      return;
    }
    final deviceId = widget.licenseStatus['deviceId']?.toString() ?? '';
    setState(() {
      _busy = true;
      _errorMsg = '';
    });
    try {
      final raw = await OnlineLicenseClient.activateByKey(
        licenseKey: licKey,
        machineId: deviceId,
        machineName: _machineName,
        osInfo: _osInfo,
      );
      final parsed = OnlineLicenseClient.parseResult(raw, machineId: deviceId, fallbackLicenseKey: licKey);
      if (parsed['ok'] == true) {
        await _applyOnlinePayload(Map<String, dynamic>.from(parsed['payload'] as Map));
        return;
      }
      final msg = (parsed['message'] ?? '').toString().trim();
      setState(() => _errorMsg = msg.isNotEmpty ? msg : 'Kích hoạt bằng key thất bại.');
    } catch (e) {
      setState(() => _errorMsg = 'Không kết nối được tới nhatminh.tech ($e)');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final code = widget.licenseStatus['code'] as int? ?? -1;
    final deviceId = widget.licenseStatus['deviceId']?.toString() ?? 'N/A';
    final statusTitle = code == 1
        ? 'License PDA đã hết hạn (${widget.licenseStatus['expireDate'] ?? ''})'
        : (code == 2 ? 'License không khớp thiết bị PDA này' : 'Thiết bị PDA chưa được cấp License');
    return Scaffold(
      backgroundColor: AppTokens.background,
      appBar: AppBar(
        backgroundColor: AppTokens.headerBg,
        foregroundColor: Colors.white,
        title: const Text('Kích hoạt License PDA', style: TextStyle(fontSize: 16, fontWeight: FontWeight.w800)),
      ),
      body: ListView(
        padding: const EdgeInsets.all(14),
        children: [
          Container(
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: AppTokens.surface,
              borderRadius: BorderRadius.circular(12),
              border: Border.all(color: AppTokens.dangerBorder, width: 1.4),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Row(
                  children: [
                    const Icon(Icons.verified_user_outlined, color: AppTokens.danger, size: 22),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(
                        statusTitle,
                        style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w800, color: AppTokens.danger),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                const Text(
                  'Mã máy PDA (gửi mã này cho quản trị viên để cấp bản quyền):',
                  style: TextStyle(fontSize: 12.5, fontWeight: FontWeight.w700, color: AppTokens.textSecondary),
                ),
                const SizedBox(height: 6),
                Container(
                  padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                  decoration: BoxDecoration(
                    color: AppTokens.primaryLight,
                    borderRadius: BorderRadius.circular(8),
                    border: Border.all(color: AppTokens.primary),
                  ),
                  child: Row(
                    children: [
                      Expanded(
                        child: SelectableText(
                          deviceId,
                          style: const TextStyle(
                            fontSize: 15,
                            fontFamily: 'monospace',
                            fontWeight: FontWeight.w900,
                            color: AppTokens.primaryDark,
                          ),
                        ),
                      ),
                      TextButton.icon(
                        onPressed: () {
                          Clipboard.setData(ClipboardData(text: deviceId));
                          ScaffoldMessenger.of(context).showSnackBar(
                            const SnackBar(content: Text('Đã copy mã máy PDA'), duration: Duration(seconds: 2)),
                          );
                        },
                        icon: const Icon(Icons.copy_rounded, size: 18),
                        label: const Text('Copy', style: TextStyle(fontWeight: FontWeight.w800)),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 12),
          Container(
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: AppTokens.surface,
              borderRadius: BorderRadius.circular(12),
              border: Border.all(color: AppTokens.border),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                const Text(
                  'Cách 1: Kích hoạt Online (nhatminh.tech)',
                  style: TextStyle(fontSize: 14, fontWeight: FontWeight.w800, color: AppTokens.textMain),
                ),
                const SizedBox(height: 10),
                SizedBox(
                  height: 44,
                  child: ElevatedButton.icon(
                    style: ElevatedButton.styleFrom(
                      backgroundColor: AppTokens.primary,
                      foregroundColor: Colors.white,
                      elevation: 0,
                      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                    ),
                    onPressed: (_busy || _waitingActivation) ? null : _activateByMachine,
                    icon: const Icon(Icons.cloud_done_rounded, size: 20),
                    label: Text(
                      _busy ? 'Đang kiểm tra...' : 'KÍCH HOẠT TỰ ĐỘNG THEO MÁY',
                      style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w800),
                    ),
                  ),
                ),
                const SizedBox(height: 8),
                SizedBox(
                  height: 42,
                  child: OutlinedButton.icon(
                    style: OutlinedButton.styleFrom(
                      foregroundColor: _waitingActivation ? AppTokens.danger : AppTokens.primaryDark,
                      side: BorderSide(color: _waitingActivation ? AppTokens.danger : AppTokens.primary, width: 1.4),
                      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                    ),
                    onPressed: _busy ? null : _toggleWaitActivation,
                    icon: Icon(_waitingActivation ? Icons.stop_circle_outlined : Icons.hourglass_top_rounded, size: 19),
                    label: Text(
                      _waitingActivation ? 'ĐANG CHỜ ADMIN... (BẤM ĐỂ DỪNG)' : 'CHỜ ADMIN KÍCH HOẠT',
                      style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w800),
                    ),
                  ),
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: _licenseKeyCtrl,
                  textCapitalization: TextCapitalization.characters,
                  style: const TextStyle(fontSize: 13.5, fontFamily: 'monospace', fontWeight: FontWeight.w800),
                  decoration: const InputDecoration(
                    labelText: 'License Key',
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 8),
                SizedBox(
                  height: 42,
                  child: ElevatedButton.icon(
                    style: ElevatedButton.styleFrom(
                      backgroundColor: AppTokens.primaryDark,
                      foregroundColor: Colors.white,
                      elevation: 0,
                      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                    ),
                    onPressed: (_busy || _waitingActivation) ? null : _activateByKey,
                    icon: const Icon(Icons.vpn_key_rounded, size: 19),
                    label: const Text('KÍCH HOẠT BẰNG LICENSE KEY', style: TextStyle(fontSize: 13, fontWeight: FontWeight.w800)),
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 12),
          Container(
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: AppTokens.surface,
              borderRadius: BorderRadius.circular(12),
              border: Border.all(color: AppTokens.border),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                const Text(
                  'Cách 2: Dán mã kích hoạt (Offline)',
                  style: TextStyle(fontSize: 14, fontWeight: FontWeight.w800, color: AppTokens.textMain),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: _keyCtrl,
                  maxLines: 3,
                  style: const TextStyle(fontSize: 12.5, fontFamily: 'monospace'),
                  decoration: const InputDecoration(
                    labelText: 'Mã License (JSON hoặc Base64)',
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 10),
                SizedBox(
                  height: 44,
                  child: OutlinedButton.icon(
                    style: OutlinedButton.styleFrom(
                      foregroundColor: AppTokens.primaryDark,
                      side: const BorderSide(color: AppTokens.primary, width: 1.4),
                      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                    ),
                    onPressed: _busy ? null : _activateManual,
                    icon: const Icon(Icons.key_rounded, size: 20),
                    label: const Text('KÍCH HOẠT BẰNG MÃ', style: TextStyle(fontSize: 13.5, fontWeight: FontWeight.w800)),
                  ),
                ),
              ],
            ),
          ),
          if (_errorMsg.isNotEmpty) ...[
            const SizedBox(height: 12),
            Container(
              padding: const EdgeInsets.all(10),
              decoration: BoxDecoration(
                color: AppTokens.dangerLight,
                borderRadius: BorderRadius.circular(8),
                border: Border.all(color: AppTokens.dangerBorder),
              ),
              child: Text(
                _errorMsg,
                style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w700, color: AppTokens.danger),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class LoginPdaScreen extends StatefulWidget {
  final String initialServerUrl;
  final ValueChanged<Map<String, dynamic>> onLoginSuccess;

  const LoginPdaScreen({
    super.key,
    required this.initialServerUrl,
    required this.onLoginSuccess,
  });

  @override
  State<LoginPdaScreen> createState() => _LoginPdaScreenState();
}

class _LoginPdaScreenState extends State<LoginPdaScreen> {
  static const MethodChannel _triggerChannel = MethodChannel('com.kholocal.pda/trigger');

  late final TextEditingController _usernameController;
  late final TextEditingController _passwordController;
  late final TextEditingController _fullNameController;
  late final TextEditingController _ipHostController;
  late final TextEditingController _ipPortController;

  late final FocusNode _usernameFocus;
  late final FocusNode _passwordFocus;
  late final FocusNode _fullNameFocus;

  String _serverUrl = '';
  bool _obscurePassword = true;
  bool _isLoading = false;
  bool _isCheckingServer = false;
  bool _isServerOnline = false;
  bool _hasAccounts = true;
  bool _isSetupAdminMode = false;
  bool _showServerConfig = false;
  String _errorMessage = '';

  final StringBuffer _loginKeyBuffer = StringBuffer();
  DateTime _loginLastKeyTime = DateTime.fromMillisecondsSinceEpoch(0);

  @override
  void initState() {
    super.initState();
    _serverUrl = widget.initialServerUrl.trim();
    _usernameController = TextEditingController();
    _passwordController = TextEditingController();
    _fullNameController = TextEditingController();
    _ipHostController = TextEditingController();
    _ipPortController = TextEditingController(text: '3000');
    _syncIpControllersFromUrl(_serverUrl);
    _usernameFocus = FocusNode();
    _passwordFocus = FocusNode();
    _fullNameFocus = FocusNode();

    _triggerChannel.setMethodCallHandler(_handleTriggerMethodCall);
    HardwareKeyboard.instance.addHandler(_handleKeyEvent);

    if (!Platform.environment.containsKey('FLUTTER_TEST')) {
      _checkServerStatus();
    }
  }

  @override
  void dispose() {
    HardwareKeyboard.instance.removeHandler(_handleKeyEvent);
    _usernameController.dispose();
    _passwordController.dispose();
    _fullNameController.dispose();
    _ipHostController.dispose();
    _ipPortController.dispose();
    _usernameFocus.dispose();
    _passwordFocus.dispose();
    _fullNameFocus.dispose();
    super.dispose();
  }

  void _syncIpControllersFromUrl(String url) =>
      _syncServerIpControllers(url, _ipHostController, _ipPortController);

  String _buildServerUrlFromInputs(String rawHost, String rawPort) =>
      _buildServerApiUrl(rawHost, rawPort);

  Future<dynamic> _apiGet(String endpoint) async {
    if (_serverUrl.trim().isEmpty) return null;
    try {
      final request = await _sharedLanHttpClient.getUrl(Uri.parse('$_serverUrl$endpoint'));
      request.persistentConnection = false;
      final response = await request.close().timeout(const Duration(seconds: 4));
      if (response.statusCode == 200) {
        final text = await response.transform(utf8.decoder).join();
        return jsonDecode(text);
      }
      await response.drain<void>();
    } catch (_) {}
    return null;
  }

  Future<dynamic> _apiPost(String endpoint, dynamic body) async {
    if (_serverUrl.trim().isEmpty) return null;
    try {
      final request = await _sharedLanHttpClient.postUrl(Uri.parse('$_serverUrl$endpoint'));
      request.persistentConnection = false;
      final payloadBytes = utf8.encode(jsonEncode(body));
      request.headers.contentType = ContentType.json;
      request.contentLength = payloadBytes.length;
      request.add(payloadBytes);
      final response = await request.close().timeout(const Duration(seconds: 10));
      final text = await response.transform(utf8.decoder).join();
      return jsonDecode(text);
    } catch (_) {}
    return null;
  }

  Future<void> _checkServerStatus() async {
    if (_isCheckingServer) return;
    setState(() => _isCheckingServer = true);
    bool online = false;
    bool hasAccounts = true;
    try {
      final healthRes = await _apiGet('/health');
      if (healthRes != null && healthRes['status'] == 'ok') {
        online = true;
      }
      final hasRes = await _apiGet('/accounts/has-any');
      if (hasRes != null && hasRes is Map) {
        hasAccounts = (hasRes['has_accounts'] == true) || ((hasRes['count'] as num?)?.toInt() ?? 0) > 0;
      }
    } catch (_) {
    } finally {
      if (mounted) {
        setState(() {
          _isCheckingServer = false;
          _isServerOnline = online;
          _hasAccounts = hasAccounts;
          if (!hasAccounts && online) {
            _isSetupAdminMode = true;
          }
        });
      }
    }
  }

  Future<void> _saveAndTestServerUrl() async {
    final newUrl = _buildServerUrlFromInputs(_ipHostController.text, _ipPortController.text);
    if (newUrl.isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Vui lòng nhập địa chỉ IP máy chủ.', style: TextStyle(fontWeight: FontWeight.w700)),
          backgroundColor: AppTokens.danger,
          duration: Duration(seconds: 2),
        ),
      );
      return;
    }
    setState(() {
      _serverUrl = newUrl;
      _syncIpControllersFromUrl(newUrl);
    });
    try {
      await _triggerChannel.invokeMethod('saveConfig', {
        'serverUrl': newUrl,
      });
    } catch (_) {}
    await _checkServerStatus();
    if (mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            _isServerOnline ? 'Kết nối máy chủ thành công!' : 'Không thể kết nối tới $_serverUrl',
            style: const TextStyle(fontWeight: FontWeight.w700),
          ),
          backgroundColor: _isServerOnline ? AppTokens.success : AppTokens.danger,
          duration: const Duration(seconds: 2),
        ),
      );
    }
  }

  Future<dynamic> _handleTriggerMethodCall(MethodCall call) async {
    if (call.method == 'onTagScanned') {
      final epc = call.arguments?['epc']?.toString();
      if (epc != null && epc.isNotEmpty) {
        _handleScannedText(epc);
      }
    }
  }

  void _handleScannedText(String text) {
    final clean = text.replaceAll(' ', '').trim();
    if (clean.isEmpty || !mounted) return;
    HapticFeedback.lightImpact();
    setState(() {
      _usernameController.text = clean;
      _errorMessage = '';
    });
    _passwordFocus.requestFocus();
  }

  bool _handleKeyEvent(KeyEvent event) {
    if (event is! KeyDownEvent) return false;
    final now = DateTime.now();
    if (now.difference(_loginLastKeyTime).inMilliseconds > 180) {
      _loginKeyBuffer.clear();
    }
    _loginLastKeyTime = now;
    final key = event.logicalKey;
    if (key == LogicalKeyboardKey.enter || key == LogicalKeyboardKey.numpadEnter) {
      final raw = _loginKeyBuffer.toString().trim();
      _loginKeyBuffer.clear();
      if (raw.isNotEmpty) {
        _handleScannedText(raw);
        return true;
      }
      if (!_isLoading) {
        if (_isSetupAdminMode) {
          _submitSetupAdmin();
        } else {
          _submitLogin();
        }
        return true;
      }
      return false;
    }
    final ch = event.character;
    if (ch != null && ch.isNotEmpty && RegExp(r'^[0-9a-fA-FA-Z\-_]$').hasMatch(ch)) {
      _loginKeyBuffer.write(ch);
    }
    return false;
  }

  Future<void> _submitLogin() async {
    final username = _usernameController.text.trim();
    final password = _passwordController.text;
    if (username.isEmpty || password.isEmpty) {
      setState(() => _errorMessage = 'Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.');
      HapticFeedback.heavyImpact();
      return;
    }
    setState(() {
      _isLoading = true;
      _errorMessage = '';
    });
    try {
      final res = await _apiPost('/accounts/login', {
        'username': username,
        'password': password,
      });
      if (!mounted) return;
      if (res == null) {
        setState(() {
          _isLoading = false;
          _isServerOnline = false;
          _errorMessage = 'Không thể kết nối máy chủ WMS tại $_serverUrl. Vui lòng kiểm tra địa chỉ IP và WiFi.';
        });
        HapticFeedback.heavyImpact();
        return;
      }
      if (res['success'] == true && res['account'] is Map) {
        final account = Map<String, dynamic>.from(res['account']);
        try {
          await _triggerChannel.invokeMethod('saveUserSession', {
            'session': jsonEncode(account),
          });
          await _triggerChannel.invokeMethod('saveConfig', {
            'serverUrl': _serverUrl,
          });
        } catch (_) {}
        HapticFeedback.mediumImpact();
        widget.onLoginSuccess(account);
      } else {
        setState(() {
          _isLoading = false;
          _errorMessage = res['error']?.toString() ?? 'Tên đăng nhập hoặc mật khẩu không chính xác.';
        });
        HapticFeedback.heavyImpact();
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _isLoading = false;
          _errorMessage = 'Lỗi kết nối: ${e.toString()}';
        });
        HapticFeedback.heavyImpact();
      }
    }
  }

  Future<void> _submitSetupAdmin() async {
    final fullName = _fullNameController.text.trim();
    final username = _usernameController.text.trim();
    final password = _passwordController.text;
    if (fullName.isEmpty) {
      setState(() => _errorMessage = 'Vui lòng nhập họ và tên quản trị viên.');
      HapticFeedback.heavyImpact();
      return;
    }
    if (username.length < 3 || username.contains(' ')) {
      setState(() => _errorMessage = 'Tên đăng nhập phải từ 3 ký tự trở lên và không có dấu cách.');
      HapticFeedback.heavyImpact();
      return;
    }
    if (password.length < 4) {
      setState(() => _errorMessage = 'Mật khẩu phải từ 4 ký tự trở lên.');
      HapticFeedback.heavyImpact();
      return;
    }
    setState(() {
      _isLoading = true;
      _errorMessage = '';
    });
    try {
      final res = await _apiPost('/accounts/setup-admin', {
        'full_name': fullName,
        'username': username,
        'password': password,
      });
      if (!mounted) return;
      if (res == null) {
        setState(() {
          _isLoading = false;
          _errorMessage = 'Không thể kết nối máy chủ WMS tại $_serverUrl.';
        });
        HapticFeedback.heavyImpact();
        return;
      }
      if (res['success'] == true && res['account'] is Map) {
        final account = Map<String, dynamic>.from(res['account']);
        try {
          await _triggerChannel.invokeMethod('saveUserSession', {
            'session': jsonEncode(account),
          });
          await _triggerChannel.invokeMethod('saveConfig', {
            'serverUrl': _serverUrl,
          });
        } catch (_) {}
        HapticFeedback.mediumImpact();
        widget.onLoginSuccess(account);
      } else {
        setState(() {
          _isLoading = false;
          _errorMessage = res['error']?.toString() ?? 'Không tạo được tài khoản quản trị viên.';
        });
        HapticFeedback.heavyImpact();
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _isLoading = false;
          _errorMessage = 'Lỗi: ${e.toString()}';
        });
        HapticFeedback.heavyImpact();
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: const SystemUiOverlayStyle(
        statusBarColor: AppTokens.headerBg,
        statusBarIconBrightness: Brightness.light,
        statusBarBrightness: Brightness.dark,
        systemNavigationBarColor: AppTokens.surface,
        systemNavigationBarIconBrightness: Brightness.dark,
      ),
      child: Scaffold(
        backgroundColor: AppTokens.background,
        body: SafeArea(
          child: Center(
            child: SingleChildScrollView(
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 420),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Container(
                      width: double.infinity,
                      padding: const EdgeInsets.symmetric(vertical: 20, horizontal: 16),
                      decoration: BoxDecoration(
                        color: AppTokens.headerBg,
                        borderRadius: BorderRadius.circular(16),
                        boxShadow: [
                          BoxShadow(
                            color: Colors.black.withValues(alpha: 0.12),
                            blurRadius: 10,
                            offset: const Offset(0, 4),
                          ),
                        ],
                      ),
                      child: Column(
                        children: [
                          ClipRRect(
                            borderRadius: BorderRadius.circular(12),
                            child: Image.asset(
                              'assets/logo.png',
                              width: 64,
                              height: 64,
                              errorBuilder: (_, _, _) => Container(
                                width: 64,
                                height: 64,
                                decoration: BoxDecoration(
                                  color: AppTokens.headerSurface,
                                  borderRadius: BorderRadius.circular(12),
                                ),
                                child: const Icon(
                                  Icons.warehouse_rounded,
                                  size: 36,
                                  color: Colors.white,
                                ),
                              ),
                            ),
                          ),
                          const SizedBox(height: 12),
                          const Text(
                            'WMS UTOUCH 2',
                            style: TextStyle(
                              fontSize: 21,
                              fontWeight: FontWeight.w900,
                              letterSpacing: 0.5,
                              color: Colors.white,
                            ),
                          ),
                          const SizedBox(height: 4),
                          const Text(
                            'HỆ THỐNG KHO RFID CẦM TAY',
                            style: TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w700,
                              letterSpacing: 1.1,
                              color: Color(0xFF94A3B8),
                            ),
                          ),
                          const SizedBox(height: 12),
                          InkWell(
                            borderRadius: BorderRadius.circular(99),
                            onTap: () {
                              setState(() => _showServerConfig = !_showServerConfig);
                            },
                            child: Container(
                              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
                              decoration: BoxDecoration(
                                color: _isServerOnline ? const Color(0xFF14532D) : const Color(0xFF7F1D1D),
                                borderRadius: BorderRadius.circular(99),
                                border: Border.all(
                                  color: _isServerOnline ? const Color(0xFF22C55E) : const Color(0xFFF87171),
                                  width: 1.2,
                                ),
                              ),
                              child: Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Container(
                                    width: 8,
                                    height: 8,
                                    decoration: BoxDecoration(
                                      shape: BoxShape.circle,
                                      color: _isServerOnline ? const Color(0xFF4ADE80) : const Color(0xFFFCA5A5),
                                    ),
                                  ),
                                  const SizedBox(width: 6),
                                  Flexible(
                                    child: Text(
                                      _isServerOnline ? 'Máy chủ Online · $_serverHostText' : 'Máy chủ Offline · Cấu hình',
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                      style: const TextStyle(
                                        fontSize: 12,
                                        fontWeight: FontWeight.w800,
                                        color: Colors.white,
                                      ),
                                    ),
                                  ),
                                  const SizedBox(width: 4),
                                  Icon(
                                    _showServerConfig ? Icons.keyboard_arrow_up_rounded : Icons.tune_rounded,
                                    size: 14,
                                    color: Colors.white,
                                  ),
                                ],
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
                    const SizedBox(height: 14),
                    Container(
                      padding: const EdgeInsets.all(18),
                      decoration: BoxDecoration(
                        color: AppTokens.surface,
                        borderRadius: BorderRadius.circular(16),
                        border: Border.all(color: AppTokens.border, width: 1.2),
                        boxShadow: [
                          BoxShadow(
                            color: Colors.black.withValues(alpha: 0.05),
                            blurRadius: 8,
                            offset: const Offset(0, 2),
                          ),
                        ],
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            _isSetupAdminMode ? 'KHỞI TẠO QUẢN TRỊ VIÊN' : 'ĐĂNG NHẬP NHÂN VIÊN',
                            textAlign: TextAlign.center,
                            style: const TextStyle(
                              fontSize: 17,
                              fontWeight: FontWeight.w900,
                              color: AppTokens.textMain,
                            ),
                          ),
                          const SizedBox(height: 4),
                          Text(
                            _isSetupAdminMode
                                ? 'Hệ thống chưa có tài khoản. Vui lòng tạo tài khoản quản trị ban đầu.'
                                : 'Nhập tài khoản nhân viên hoặc quét mã barcode/RFID',
                            textAlign: TextAlign.center,
                            style: const TextStyle(
                              fontSize: 12.5,
                              fontWeight: FontWeight.w600,
                              color: AppTokens.textHint,
                            ),
                          ),
                          const SizedBox(height: 16),
                          if (_errorMessage.isNotEmpty) ...[
                            Container(
                              padding: const EdgeInsets.all(10),
                              decoration: BoxDecoration(
                                color: AppTokens.dangerLight,
                                borderRadius: BorderRadius.circular(8),
                                border: Border.all(color: AppTokens.dangerBorder, width: 1.2),
                              ),
                              child: Row(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  const Icon(Icons.error_outline_rounded, color: AppTokens.danger, size: 20),
                                  const SizedBox(width: 8),
                                  Expanded(
                                    child: Text(
                                      _errorMessage,
                                      style: const TextStyle(
                                        fontSize: 13,
                                        fontWeight: FontWeight.w700,
                                        color: AppTokens.danger,
                                      ),
                                    ),
                                  ),
                                ],
                              ),
                            ),
                            const SizedBox(height: 14),
                          ],
                          if (_showServerConfig) ...[
                            Container(
                              padding: const EdgeInsets.all(12),
                              decoration: BoxDecoration(
                                color: AppTokens.surfaceHeader,
                                borderRadius: BorderRadius.circular(10),
                                border: Border.all(color: AppTokens.border, width: 1.2),
                              ),
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.stretch,
                                children: [
                                  const Text(
                                    'Cấu hình IP máy chủ WMS (PC)',
                                    style: TextStyle(
                                      fontSize: 13,
                                      fontWeight: FontWeight.w800,
                                      color: AppTokens.textMain,
                                    ),
                                  ),
                                  const SizedBox(height: 8),
                                  Row(
                                    children: [
                                      Expanded(
                                        flex: 7,
                                        child: TextField(
                                          controller: _ipHostController,
                                          keyboardType: TextInputType.url,
                                          style: const TextStyle(
                                            fontSize: 14,
                                            fontFamily: 'monospace',
                                            fontWeight: FontWeight.w800,
                                            color: AppTokens.textMain,
                                          ),
                                          decoration: const InputDecoration(
                                            labelText: 'IP máy chủ',
                                            isDense: true,
                                            contentPadding: EdgeInsets.symmetric(horizontal: 10, vertical: 10),
                                          ),
                                        ),
                                      ),
                                      const SizedBox(width: 6),
                                      Expanded(
                                        flex: 3,
                                        child: TextField(
                                          controller: _ipPortController,
                                          keyboardType: TextInputType.number,
                                          style: const TextStyle(
                                            fontSize: 14,
                                            fontFamily: 'monospace',
                                            fontWeight: FontWeight.w800,
                                            color: AppTokens.textMain,
                                          ),
                                          decoration: const InputDecoration(
                                            labelText: 'Cổng',
                                            hintText: '3000',
                                            isDense: true,
                                            contentPadding: EdgeInsets.symmetric(horizontal: 10, vertical: 10),
                                          ),
                                        ),
                                      ),
                                    ],
                                  ),
                                  const SizedBox(height: 8),
                                  SizedBox(
                                    height: 38,
                                    child: ElevatedButton.icon(
                                      style: ElevatedButton.styleFrom(
                                        backgroundColor: AppTokens.primary,
                                        foregroundColor: Colors.white,
                                        elevation: 0,
                                        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                                      ),
                                      onPressed: _isCheckingServer ? null : _saveAndTestServerUrl,
                                      icon: _isCheckingServer
                                          ? const SizedBox(
                                              width: 16,
                                              height: 16,
                                              child: CircularProgressIndicator(color: Colors.white, strokeWidth: 2),
                                            )
                                          : const Icon(Icons.sync_rounded, size: 16),
                                      label: const Text(
                                        'Lưu IP & Kiểm tra kết nối',
                                        style: TextStyle(fontSize: 13, fontWeight: FontWeight.w800),
                                      ),
                                    ),
                                  ),
                                ],
                              ),
                            ),
                            const SizedBox(height: 14),
                          ],
                          if (_isSetupAdminMode) ...[
                            TextField(
                              controller: _fullNameController,
                              focusNode: _fullNameFocus,
                              textInputAction: TextInputAction.next,
                              style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: AppTokens.textMain),
                              decoration: const InputDecoration(
                                labelText: 'Họ và tên',
                                hintText: 'VD: Nguyễn Trọng Minh',
                                prefixIcon: Icon(Icons.badge_rounded, color: AppTokens.textSecondary, size: 20),
                                isDense: true,
                              ),
                            ),
                            const SizedBox(height: 12),
                          ],
                          TextField(
                            controller: _usernameController,
                            focusNode: _usernameFocus,
                            textInputAction: TextInputAction.next,
                            style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: AppTokens.textMain),
                            decoration: const InputDecoration(
                              labelText: 'Tên đăng nhập',
                              hintText: 'VD: minh, admin, huongkt...',
                              prefixIcon: Icon(Icons.person_rounded, color: AppTokens.textSecondary, size: 20),
                              isDense: true,
                            ),
                          ),
                          const SizedBox(height: 12),
                          TextField(
                            controller: _passwordController,
                            focusNode: _passwordFocus,
                            obscureText: _obscurePassword,
                            textInputAction: TextInputAction.done,
                            onSubmitted: (_) {
                              if (!_isLoading) {
                                if (_isSetupAdminMode) {
                                  _submitSetupAdmin();
                                } else {
                                  _submitLogin();
                                }
                              }
                            },
                            style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: AppTokens.textMain),
                            decoration: InputDecoration(
                              labelText: 'Mật khẩu',
                              hintText: '••••••••',
                              prefixIcon: const Icon(Icons.lock_rounded, color: AppTokens.textSecondary, size: 20),
                              suffixIcon: IconButton(
                                icon: Icon(
                                  _obscurePassword ? Icons.visibility_off_rounded : Icons.visibility_rounded,
                                  color: AppTokens.textSecondary,
                                  size: 20,
                                ),
                                onPressed: () {
                                  setState(() => _obscurePassword = !_obscurePassword);
                                },
                              ),
                              isDense: true,
                            ),
                          ),
                          const SizedBox(height: 18),
                          SizedBox(
                            height: 48,
                            child: ElevatedButton(
                              style: ElevatedButton.styleFrom(
                                backgroundColor: AppTokens.primary,
                                foregroundColor: Colors.white,
                                elevation: 0,
                                shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                              ),
                              onPressed: _isLoading
                                  ? null
                                  : () {
                                      if (_isSetupAdminMode) {
                                        _submitSetupAdmin();
                                      } else {
                                        _submitLogin();
                                      }
                                    },
                              child: _isLoading
                                  ? const SizedBox(
                                      width: 22,
                                      height: 22,
                                      child: CircularProgressIndicator(color: Colors.white, strokeWidth: 2.5),
                                    )
                                  : Text(
                                      _isSetupAdminMode ? 'TẠO TÀI KHOẢN ADMIN & ĐĂNG NHẬP' : 'ĐĂNG NHẬP HỆ THỐNG',
                                      style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w900),
                                    ),
                            ),
                          ),
                          if (!_hasAccounts || _isSetupAdminMode) ...[
                            const SizedBox(height: 10),
                            TextButton(
                              onPressed: () {
                                setState(() {
                                  _isSetupAdminMode = !_isSetupAdminMode;
                                  _errorMessage = '';
                                });
                              },
                              child: Text(
                                _isSetupAdminMode ? 'Quay lại màn hình đăng nhập' : 'Tạo tài khoản quản trị viên mới',
                                style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w800, color: AppTokens.primary),
                              ),
                            ),
                          ],
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }

  String get _serverHostText {
    try {
      final uri = Uri.parse(_serverUrl);
      return '${uri.host}${uri.hasPort ? ":${uri.port}" : ""}';
    } catch (_) {
      return _serverUrl;
    }
  }
}

class MainPdaScreen extends StatefulWidget {
  final Map<String, dynamic>? account;
  final VoidCallback? onLogout;
  final String? initialServerUrl;
  final Map<String, dynamic>? licenseInfo;
  final ValueChanged<Map<String, dynamic>>? onLicenseUpdated;

  const MainPdaScreen({
    super.key,
    this.account,
    this.onLogout,
    this.initialServerUrl,
    this.licenseInfo,
    this.onLicenseUpdated,
  });

  @override
  State<MainPdaScreen> createState() => _MainPdaScreenState();
}

class _MainPdaScreenState extends State<MainPdaScreen> with WidgetsBindingObserver {
  static const MethodChannel _triggerChannel = MethodChannel('com.kholocal.pda/trigger');

  int _currentIndex = 0;
  String _serverUrl = '';
  bool _isConnected = false;
  bool _syncingLicense = false;
  int _rfPowerDbm = 30;
  bool _soundEnabled = true;

  late final TextEditingController _ipHostController;
  late final TextEditingController _ipPortController;

  final List<String> _binsList = [];
  String _selectedBin = '';

  final List<Map<String, dynamic>> _itemsList = [];
  Map<String, dynamic>? _selectedItem;
  final List<Map<String, dynamic>> _suppliersList = [];
  Map<String, dynamic>? _selectedSupplier;
  final List<Map<String, dynamic>> _inboundOrdersList = [];
  Map<String, dynamic>? _selectedInboundPo;

  final List<Map<String, dynamic>> _pendingInboundTags = [];
  final Set<String> _pendingInboundEpcSet = {};
  final Set<String> _inboundRejectedEpcs = {};
  bool _inboundIsBulkMode = false;
  int _inboundBulkQty = 1;
  final TextEditingController _inboundBulkQtyCtrl = TextEditingController(text: '1');
  final TextEditingController _inboundBulkBarcodeCtrl = TextEditingController();
  bool _isQtyDialogShowing = false;

  final List<Map<String, dynamic>> _gdnList = [];
  Map<String, dynamic>? _selectedGdn;
  final Set<String> _outboundScannedEpcs = {};
  final Set<String> _outboundRejectedEpcs = {};
  final List<Map<String, dynamic>> _outboundScannedList = [];

  final Map<String, Map<String, dynamic>> _knownAssetsByEpc = {};
  final Map<String, Map<String, dynamic>> _allAssetsByEpc = {};
  bool _isStocktaking = false;
  String _stocktakeSelectedSku = '';
  final Set<String> _stocktakeScannedEpcs = {};
  final List<Map<String, dynamic>> _stocktakeScannedList = [];
  int _stocktakeMatchedCount = 0;
  int _stocktakeMisplacedCount = 0;
  int _stocktakeUnknownCount = 0;

  late final TextEditingController _searchController;
  String _searchQuery = '';
  String _selectedSearchKey = '';
  String _searchTargetEpc = '';
  String _searchLastScannedEpc = '';
  final Set<String> _searchMatchedEpcs = {};
  final List<Map<String, dynamic>> _searchMatchedList = [];
  Timer? _geigerTimer;
  double _geigerSmoothedRssi = -82.0;
  int _geigerSignalPercent = 0;
  int _geigerLastRssi = 0;
  DateTime? _geigerLastHitAt;
  DateTime? _geigerLastBeepAt;

  bool _isTriggerActive = false;
  Timer? _uiThrottleTimer;
  Timer? _heartbeatTimer;
  bool _healthCheckRunning = false;
  int _lastFeedbackMs = 0;
  String _lastToastMessage = '';
  int _lastToastTimeMs = 0;
  final StringBuffer _keyBuffer = StringBuffer();
  DateTime _lastKeyTime = DateTime.fromMillisecondsSinceEpoch(0);

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    if (widget.initialServerUrl != null && widget.initialServerUrl!.trim().isNotEmpty) {
      _serverUrl = widget.initialServerUrl!.trim();
    }
    _ipHostController = TextEditingController();
    _ipPortController = TextEditingController(text: '3000');
    _searchController = TextEditingController();
    _syncIpControllersFromUrl(_serverUrl);
    _triggerChannel.setMethodCallHandler(_handleTriggerMethodCall);
    HardwareKeyboard.instance.addHandler(_handleKeyEvent);
    _detectDeviceModel();
    _syncContinuousScanMode();
    _checkServerConnection();
    _loadInitialData();
    if (!Platform.environment.containsKey('FLUTTER_TEST')) {
      _heartbeatTimer = Timer.periodic(const Duration(seconds: 5), (_) {
        _pollServerHeartbeat();
      });
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) {
      _pollServerHeartbeat();
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    HardwareKeyboard.instance.removeHandler(_handleKeyEvent);
    _uiThrottleTimer?.cancel();
    _heartbeatTimer?.cancel();
    _geigerTimer?.cancel();
    _ipHostController.dispose();
    _ipPortController.dispose();
    _searchController.dispose();
    _inboundBulkQtyCtrl.dispose();
    _inboundBulkBarcodeCtrl.dispose();
    super.dispose();
  }

  void _syncIpControllersFromUrl(String url) =>
      _syncServerIpControllers(url, _ipHostController, _ipPortController);

  String _buildServerUrlFromInputs(String rawHost, String rawPort) =>
      _buildServerApiUrl(rawHost, rawPort);

  Future<void> _detectDeviceModel() async {
    try {
      final info = await _triggerChannel.invokeMethod('getDeviceInfo');
      if (info is Map && mounted) {
        final savedUrl = (info['serverUrl']?.toString() ?? '').trim();
        final savedPower = (info['rfPower'] as num?)?.toInt();
        final savedSound = info['soundEnabled'];
        var urlChanged = false;
        setState(() {
          if (savedPower != null) _rfPowerDbm = savedPower.clamp(5, 33);
          if (savedSound is bool) _soundEnabled = savedSound;
          if (savedUrl.isNotEmpty && savedUrl != _serverUrl) {
            _serverUrl = savedUrl;
            _syncIpControllersFromUrl(savedUrl);
            urlChanged = true;
          }
        });
        if (urlChanged) {
          _checkServerConnection();
          _loadInitialData();
        }
      }
    } catch (_) {}
  }

  Future<void> _applyPowerDbm(int powerDbm, {bool showFeedback = true}) async {
    final clamped = powerDbm.clamp(5, 33);
    setState(() => _rfPowerDbm = clamped);
    try {
      final res = await _triggerChannel.invokeMethod('setPower', {'power': clamped});
      if (res is Map && mounted) {
        setState(() {
          _rfPowerDbm = (res['rfPower'] as num?)?.toInt().clamp(5, 33) ?? clamped;
        });
      }
    } catch (_) {}
    if (showFeedback) {
      HapticFeedback.selectionClick();
      _showToast('Công suất phát: $_rfPowerDbm dBm');
    }
  }

  Future<void> _saveSettingsAndConnect() async {
    final newUrl = _buildServerUrlFromInputs(_ipHostController.text, _ipPortController.text);
    if (newUrl.isEmpty) {
      _showToast('Vui lòng nhập địa chỉ IP máy chủ');
      return;
    }
    setState(() {
      _serverUrl = newUrl;
      _syncIpControllersFromUrl(newUrl);
    });
    try {
      final res = await _triggerChannel.invokeMethod('saveConfig', {
        'serverUrl': newUrl,
        'rfPower': _rfPowerDbm,
        'soundEnabled': _soundEnabled,
      });
      if (res is Map && mounted) {
        setState(() {
          _rfPowerDbm = (res['rfPower'] as num?)?.toInt().clamp(5, 33) ?? _rfPowerDbm;
          if (res['soundEnabled'] is bool) _soundEnabled = res['soundEnabled'] as bool;
        });
      }
    } catch (_) {}
    await _checkServerConnection();
    await _loadInitialData();
    if (mounted) {
      HapticFeedback.mediumImpact();
      _showToast(_isConnected ? 'Đã lưu & kết nối thành công' : 'Đã lưu · Không kết nối được máy chủ');
    }
  }

  void _scheduleUiRefresh() {
    if (_uiThrottleTimer?.isActive ?? false) return;
    _uiThrottleTimer = Timer(const Duration(milliseconds: 30), () {
      if (mounted) setState(() {});
    });
  }

  Future<void> _toggleSound(bool enabled) async {
    setState(() => _soundEnabled = enabled);
    try {
      await _triggerChannel.invokeMethod('setSoundEnabled', {'enabled': enabled});
    } catch (_) {}
    HapticFeedback.selectionClick();
    _showToast(_soundEnabled ? 'Đã bật âm báo quét thẻ' : 'Đã tắt âm báo quét thẻ');
  }

  void _playFeedback() {
    final now = DateTime.now().millisecondsSinceEpoch;
    if (now - _lastFeedbackMs > 65) {
      _lastFeedbackMs = now;
      HapticFeedback.lightImpact();
      if (_soundEnabled) {
        _triggerChannel.invokeMethod('playBeep');
      }
    }
  }

  String _formatEpc(String epc) {
    if (epc.length <= 4) return epc;
    final buffer = StringBuffer();
    for (int i = 0; i < epc.length; i += 4) {
      if (i > 0) buffer.write(' ');
      final end = (i + 4 <= epc.length) ? i + 4 : epc.length;
      buffer.write(epc.substring(i, end));
    }
    return buffer.toString();
  }

  Future<dynamic> _apiGet(String endpoint) async {
    if (_serverUrl.trim().isEmpty) return null;
    try {
      final request = await _sharedLanHttpClient.getUrl(Uri.parse('$_serverUrl$endpoint'));
      request.persistentConnection = false;
      final response = await request.close().timeout(const Duration(seconds: 4));
      if (response.statusCode == 200) {
        final text = await response.transform(utf8.decoder).join();
        if (!_isConnected && mounted) {
          setState(() => _isConnected = true);
        }
        return jsonDecode(text);
      }
      await response.drain<void>();
    } catch (_) {}
    return null;
  }

  Future<dynamic> _apiPost(String endpoint, dynamic body) async {
    if (_serverUrl.trim().isEmpty) {
      return <String, dynamic>{'error': 'Chưa cấu hình địa chỉ IP máy chủ'};
    }
    try {
      final request = await _sharedLanHttpClient.postUrl(Uri.parse('$_serverUrl$endpoint'));
      request.persistentConnection = false;
      final payloadBytes = utf8.encode(jsonEncode(body));
      request.headers.contentType = ContentType.json;
      request.contentLength = payloadBytes.length;
      request.add(payloadBytes);
      final response = await request.close().timeout(const Duration(seconds: 15));
      final text = await response.transform(utf8.decoder).join();
      if (response.statusCode >= 200 && response.statusCode < 300) {
        if (!_isConnected && mounted) {
          setState(() => _isConnected = true);
        }
        return text.trim().isEmpty ? <String, dynamic>{'status': 'ok'} : jsonDecode(text);
      }
      if (text.trim().isNotEmpty) {
        final decoded = jsonDecode(text);
        if (decoded is Map) return decoded;
      }
      return <String, dynamic>{'error': 'Máy chủ báo lỗi HTTP ${response.statusCode}'};
    } catch (e) {
      return <String, dynamic>{'error': 'Lỗi kết nối máy chủ: $e'};
    }
  }

  Future<void> _checkServerConnection() async {
    final res = await _apiGet('/health');
    if (mounted) {
      setState(() => _isConnected = (res != null && res['status'] == 'ok'));
    }
  }

  Future<void> _pollServerHeartbeat() async {
    if (_healthCheckRunning || !mounted) return;
    _healthCheckRunning = true;
    try {
      final wasConnected = _isConnected;
      final res = await _apiGet('/health');
      final nowConnected = res != null && res['status'] == 'ok';
      if (!mounted) return;
      if (nowConnected != wasConnected) {
        setState(() => _isConnected = nowConnected);
      }
      if (!wasConnected && nowConnected) {
        await _loadInitialData();
      }
    } finally {
      _healthCheckRunning = false;
    }
  }

  Future<void> _loadInitialData() async {
    final binsRes = await _apiGet('/bins');
    if (binsRes != null && binsRes['data'] is List && mounted) {
      final list = (binsRes['data'] as List)
          .map((b) => b['code']?.toString() ?? '')
          .where((code) => code.isNotEmpty)
          .toList();
      setState(() {
        _binsList
          ..clear()
          ..addAll(list);
        if (_binsList.isEmpty || !_binsList.contains(_selectedBin)) {
          _selectedBin = '';
        }
      });
    }

    final itemsRes = await _apiGet('/items');
    if (itemsRes != null && itemsRes['data'] is List && mounted) {
      setState(() {
        _itemsList
          ..clear()
          ..addAll(List<Map<String, dynamic>>.from(itemsRes['data']));
        if (_itemsList.isEmpty) {
          _selectedItem = null;
          _stocktakeSelectedSku = '';
        } else {
          if (_selectedItem == null ||
              !_itemsList.any((it) => it['sku'] == _selectedItem?['sku'])) {
            _selectedItem = _itemsList.first;
          }
          if (_stocktakeSelectedSku.isNotEmpty &&
              !_itemsList.any((it) => it['sku']?.toString() == _stocktakeSelectedSku)) {
            _stocktakeSelectedSku = '';
          }
        }
      });
    }

    final supRes = await _apiGet('/suppliers');
    if (supRes != null && supRes['data'] is List && mounted) {
      final sups = List<Map<String, dynamic>>.from(supRes['data']);
      setState(() {
        final prevId = _selectedSupplier?['id']?.toString() ?? '';
        _suppliersList
          ..clear()
          ..addAll(sups);
        if (prevId.isNotEmpty) {
          final found = _suppliersList.where((s) => (s['id']?.toString() ?? '') == prevId).toList();
          _selectedSupplier = found.isNotEmpty ? found.first : null;
        }
      });
    }

    final poRes = await _apiGet('/inbound-orders');
    if (poRes != null && poRes['data'] is List && mounted) {
      final pendingPos = List<Map<String, dynamic>>.from(poRes['data'])
          .where((p) => (p['status']?.toString() ?? 'PENDING').toUpperCase() != 'COMPLETED')
          .toList();
      setState(() {
        final prevPoId = _selectedInboundPo?['id']?.toString() ?? '';
        _inboundOrdersList
          ..clear()
          ..addAll(pendingPos);
        if (prevPoId.isNotEmpty) {
          final found = _inboundOrdersList.where((p) => (p['id']?.toString() ?? '') == prevPoId).toList();
          _selectedInboundPo = found.isNotEmpty ? found.first : null;
        }
      });
    }

    final gdnRes = await _apiGet('/goods-deliveries');
    if (gdnRes != null && gdnRes['data'] is List && mounted) {
      final pendingGdns = List<Map<String, dynamic>>.from(gdnRes['data'])
          .where((g) => (g['status']?.toString() ?? 'DRAFT') != 'COMPLETED')
          .toList();
      setState(() {
        final prevGdnId = _selectedGdn?['id']?.toString() ?? '';
        _gdnList
          ..clear()
          ..addAll(pendingGdns);
        final sameGdn = _gdnList.where((g) => g['id']?.toString() == prevGdnId).toList();
        if (sameGdn.isNotEmpty) {
          _selectedGdn = sameGdn.first;
        } else {
          _selectedGdn = _gdnList.isNotEmpty ? _gdnList.first : null;
          _outboundScannedEpcs.clear();
          _outboundRejectedEpcs.clear();
          _outboundScannedList.clear();
        }
        _recalculateOutboundMatches();
      });
    }

    final assetsRes = await _apiGet('/assets');
    if (assetsRes != null && assetsRes['data'] is List && mounted) {
      final map = <String, Map<String, dynamic>>{};
      final allMap = <String, Map<String, dynamic>>{};
      for (final a in List<Map<String, dynamic>>.from(assetsRes['data'])) {
        final epc = (a['rfid_epc']?.toString() ?? '').trim().toUpperCase();
        if (epc.isEmpty) continue;
        allMap[epc] = a;
        if ((a['status']?.toString() ?? 'IN_STOCK') == 'IN_STOCK') {
          map[epc] = a;
        }
      }
      setState(() {
        _knownAssetsByEpc
          ..clear()
          ..addAll(map);
        _allAssetsByEpc
          ..clear()
          ..addAll(allMap);
        _recalculateOutboundMatches();
      });
    }
  }

  Future<dynamic> _handleTriggerMethodCall(MethodCall call) async {
    if (call.method == 'onTriggerDown') {
      if (!_isTriggerActive) _onTriggerDown(fromNative: true);
    } else if (call.method == 'onTriggerUp') {
      if (_isTriggerActive) _onTriggerUp(fromNative: true);
    } else if (call.method == 'onBarcodeScanned') {
      final bc = call.arguments?['barcode']?.toString();
      if (bc != null && bc.isNotEmpty) _processIncomingEpc(bc, fromUhf: false);
    } else if (call.method == 'onTagsBatch') {
      if (!_isTriggerActive) return;
      final args = call.arguments;
      if (args is List) {
        for (final item in args) {
          if (item is Map) {
            final epc = item['epc']?.toString();
            final rawRssi = item['rssi'];
            final rssi = rawRssi is num ? rawRssi.toInt() : int.tryParse(rawRssi?.toString() ?? '');
            if (epc != null && epc.isNotEmpty) _processIncomingEpc(epc, rssi: rssi, fromUhf: true);
          }
        }
      }
    } else if (call.method == 'onTagScanned') {
      if (!_isTriggerActive) return;
      final epc = call.arguments?['epc']?.toString();
      final rawRssi = call.arguments?['rssi'];
      final rssi = rawRssi is num ? rawRssi.toInt() : int.tryParse(rawRssi?.toString() ?? '');
      if (epc != null && epc.isNotEmpty) _processIncomingEpc(epc, rssi: rssi, fromUhf: true);
    }
  }

  void _onTriggerDown({bool fromNative = false}) {
    if (!mounted || _currentIndex == 4 || _isTriggerActive) return;
    _inboundRejectedEpcs.clear();
    _outboundRejectedEpcs.clear();
    setState(() {
      _isTriggerActive = true;
      if (_currentIndex == 2) _isStocktaking = true;
    });
    if (!fromNative && !(_currentIndex == 0 && _inboundIsBulkMode)) {
      _triggerChannel.invokeMethod('startInventory');
    }
  }

  void _onTriggerUp({bool fromNative = false}) {
    if (!mounted) return;
    _stopGeigerBeep();
    if (_isTriggerActive || _isStocktaking) {
      setState(() {
        _isTriggerActive = false;
        if (_currentIndex == 2) _isStocktaking = false;
      });
    }
    if (!fromNative) {
      _triggerChannel.invokeMethod('stopInventory');
    }
  }

  bool get _isGeigerModeActive =>
      _currentIndex == 3 && (_searchTargetEpc.isNotEmpty || _selectedSearchKey.isNotEmpty);

  void _syncBarcodeTriggerMode() {
    _triggerChannel.invokeMethod('setBarcodeTriggerMode', {
      'enabled': _currentIndex == 0 && _inboundIsBulkMode,
    });
  }

  void _syncContinuousScanMode() {
    _syncBarcodeTriggerMode();
    final active = _isGeigerModeActive;
    List<String>? targetEpcs;
    if (active && _selectedSearchKey.isNotEmpty) {
      targetEpcs = <String>[];
      for (final entry in _knownAssetsByEpc.entries) {
        final asset = entry.value;
        final sku = (asset['sku']?.toString() ?? '').trim().toUpperCase();
        final name = (asset['name']?.toString() ?? '').trim().toUpperCase();
        final key = sku.isNotEmpty ? sku : name;
        if (key == _selectedSearchKey) {
          targetEpcs.add(entry.key);
        }
      }
    }
    _triggerChannel.invokeMethod('setContinuousMode', {
      'enabled': active,
      if (targetEpcs != null) 'targetEpcs': targetEpcs,
    });
    if (!active) {
      _stopGeigerBeep();
    }
  }

  void _updateGeigerRssi(int rssi) {
    final clamped = rssi.clamp(-90, -25).toDouble();
    final now = DateTime.now();
    if (_geigerLastHitAt == null || now.difference(_geigerLastHitAt!).inMilliseconds > 800) {
      _geigerSmoothedRssi = clamped;
    } else {
      _geigerSmoothedRssi = _geigerSmoothedRssi * 0.65 + clamped * 0.35;
    }
    final norm = ((_geigerSmoothedRssi + 82.0) / 50.0).clamp(0.0, 1.0);
    _geigerSignalPercent = (norm * 100).round();
    _geigerLastRssi = rssi;
    _geigerLastHitAt = now;
    _geigerTimer ??= Timer.periodic(const Duration(milliseconds: 50), _onGeigerTick);
  }

  void _onGeigerTick(Timer _) {
    if (!mounted || !_isTriggerActive || !_isGeigerModeActive) {
      _stopGeigerBeep();
      return;
    }
    final lastHit = _geigerLastHitAt;
    if (lastHit == null) return;
    final now = DateTime.now();
    if (now.difference(lastHit).inMilliseconds > 650) {
      if (_geigerSignalPercent != 0 || _geigerLastRssi != 0) {
        _geigerSignalPercent = 0;
        _geigerLastRssi = 0;
        _scheduleUiRefresh();
      }
      return;
    }
    final norm = (_geigerSignalPercent / 100.0).clamp(0.0, 1.0);
    final intervalMs = (750 - (norm * 665)).round().clamp(85, 750);
    if (_geigerLastBeepAt == null ||
        now.difference(_geigerLastBeepAt!).inMilliseconds >= intervalMs) {
      _geigerLastBeepAt = now;
      _playFeedback();
      if (norm >= 0.75) {
        HapticFeedback.selectionClick();
      }
    }
  }

  void _stopGeigerBeep() {
    _geigerTimer?.cancel();
    _geigerTimer = null;
    _geigerLastHitAt = null;
    _geigerLastBeepAt = null;
    if (_geigerSignalPercent != 0 || _geigerLastRssi != 0) {
      _geigerSignalPercent = 0;
      _geigerLastRssi = 0;
      if (mounted) _scheduleUiRefresh();
    }
  }

  bool _handleKeyEvent(KeyEvent event) {
    final key = event.logicalKey;
    final isTriggerKey = key == LogicalKeyboardKey.f1 ||
        key == LogicalKeyboardKey.f2 ||
        key == LogicalKeyboardKey.f3 ||
        key == LogicalKeyboardKey.f4 ||
        key == LogicalKeyboardKey.f8 ||
        key == LogicalKeyboardKey.f9 ||
        key == LogicalKeyboardKey.f10 ||
        key == LogicalKeyboardKey.f11 ||
        key == LogicalKeyboardKey.f12 ||
        key == LogicalKeyboardKey.gameButtonRight1 ||
        key == LogicalKeyboardKey.gameButtonLeft1;

    if (isTriggerKey) {
      if (event is KeyDownEvent) {
        if (!_isTriggerActive) _onTriggerDown();
      } else if (event is KeyUpEvent) {
        if (_isTriggerActive) _onTriggerUp();
      }
      return true;
    }

    if (event is! KeyDownEvent) return false;

    final now = DateTime.now();
    if (now.difference(_lastKeyTime).inMilliseconds > 180) _keyBuffer.clear();
    _lastKeyTime = now;

    if (key == LogicalKeyboardKey.enter || key == LogicalKeyboardKey.numpadEnter) {
      final raw = _keyBuffer.toString().trim();
      _keyBuffer.clear();
      if (raw.length >= 3) {
        _processIncomingEpc(raw, fromUhf: false);
        return true;
      }
      return false;
    }

    final ch = event.character;
    if (ch != null && ch.isNotEmpty && RegExp(r'^[0-9a-fA-FA-Z\-_]$').hasMatch(ch)) {
      _keyBuffer.write(ch.toUpperCase());
    }
    return false;
  }

  void _processIncomingEpc(String rawEpc, {int? rssi, bool fromUhf = false}) {
    final cleanEpc = rawEpc.replaceAll(' ', '').trim().toUpperCase();
    if (cleanEpc.isEmpty || !mounted) return;

    if (_currentIndex == 0) {
      if (_inboundIsBulkMode && fromUhf) return;
      if (_inboundRejectedEpcs.contains(cleanEpc)) return;
      if (_pendingInboundEpcSet.contains(cleanEpc)) {
        if (_inboundIsBulkMode) {
          final idx = _pendingInboundTags.indexWhere((t) => (t['epc']?.toString() ?? '') == cleanEpc);
          if (idx >= 0) {
            _playFeedback();
            _promptQuantityForBulkTag(idx);
          }
        }
        return;
      }
      var resolvedItemId = _selectedItem?['id']?.toString() ?? '';
      var resolvedSku = _selectedItem?['sku']?.toString() ?? '';
      var resolvedName = _selectedItem?['name']?.toString() ?? '';
      if (_inboundIsBulkMode) {
        Map<String, dynamic>? matchedItem;
        for (final it in _itemsList) {
          final ibc = (it['barcode']?.toString() ?? '').trim().toUpperCase();
          final isku = (it['sku']?.toString() ?? '').trim().toUpperCase();
          if ((ibc.isNotEmpty && ibc == cleanEpc) || (isku.isNotEmpty && isku == cleanEpc)) {
            matchedItem = it;
            break;
          }
        }
        if (matchedItem == null) {
          for (final it in _itemsList) {
            final ibc = (it['barcode']?.toString() ?? '').trim().toUpperCase();
            final isku = (it['sku']?.toString() ?? '').trim().toUpperCase();
            if ((ibc.length >= 4 && cleanEpc.startsWith(ibc)) || (isku.length >= 4 && cleanEpc.startsWith(isku))) {
              matchedItem = it;
              break;
            }
          }
        }
        if (matchedItem == null && _selectedItem != null) {
          matchedItem = _selectedItem;
        }
        if (matchedItem == null) {
          _inboundRejectedEpcs.add(cleanEpc);
          HapticFeedback.heavyImpact();
          _showToast('Không tìm thấy sản phẩm có mã: $cleanEpc');
          return;
        }
        resolvedItemId = matchedItem['id']?.toString() ?? '';
        resolvedSku = matchedItem['sku']?.toString() ?? '';
        resolvedName = matchedItem['name']?.toString() ?? '';
      }
      final existingAny = _allAssetsByEpc[cleanEpc];
      if (existingAny != null) {
        final exItemId = (existingAny['item_id']?.toString() ?? '').trim();
        if (exItemId.isNotEmpty && resolvedItemId.isNotEmpty && exItemId != resolvedItemId) {
          _inboundRejectedEpcs.add(cleanEpc);
          HapticFeedback.heavyImpact();
          _showToast(
            _inboundIsBulkMode
                ? 'Mã Barcode thùng $cleanEpc đã gắn với sản phẩm khác'
                : 'Thẻ ${_formatEpc(cleanEpc)} đã gắn với mặt hàng khác, không thể nhập cho sản phẩm mới',
          );
          return;
        }
      }
      final existingAsset = _knownAssetsByEpc[cleanEpc];
      if (existingAsset != null && !_inboundIsBulkMode) {
        _inboundRejectedEpcs.add(cleanEpc);
        HapticFeedback.heavyImpact();
        _showToast('Thẻ ${_formatEpc(cleanEpc)} đã có trong kho, không thể nhập lại');
        return;
      }
      _playFeedback();
      final tagQty = _inboundIsBulkMode ? (_inboundBulkQty > 0 ? _inboundBulkQty : 1) : 1;
      _pendingInboundEpcSet.add(cleanEpc);
      _pendingInboundTags.insert(0, {
        'epc': cleanEpc,
        'item_id': resolvedItemId,
        'sku': resolvedSku,
        'name': resolvedName,
        'bin': _inboundIsBulkMode ? '' : _selectedBin,
        'quantity': tagQty,
        'is_bulk': _inboundIsBulkMode ? 1 : 0,
      });
      _scheduleUiRefresh();
      if (_inboundIsBulkMode) {
        WidgetsBinding.instance.addPostFrameCallback((_) {
          _promptQuantityForBulkTag(0);
        });
      }
    } else if (_currentIndex == 1) {
      if (_selectedGdn == null) {
        _showToast('Chưa chọn phiếu xuất kho');
        return;
      }
      if (_outboundScannedEpcs.contains(cleanEpc) || _outboundRejectedEpcs.contains(cleanEpc)) return;
      final asset = _knownAssetsByEpc[cleanEpc];
      if (asset == null) {
        _outboundRejectedEpcs.add(cleanEpc);
        _showToast('Mã EPC không có trong tồn kho');
        return;
      }
      final assetItemId = (asset['item_id']?.toString() ?? '').trim();
      final assetSku = (asset['sku']?.toString() ?? '').trim();
      final assetName = (asset['name']?.toString() ?? '').trim();
      final availQty = (int.tryParse(asset['quantity']?.toString() ?? '1') ?? 1).clamp(1, 999999);
      final isBulkAsset = (int.tryParse(asset['is_bulk']?.toString() ?? '0') ?? 0) == 1;
      final isVerify = _isGdnVerify(_selectedGdn);
      final rawItems = _selectedGdn!['items'];
      Map? matchedLine;
      if (rawItems is List) {
        for (final rawLine in rawItems) {
          if (rawLine is Map) {
            final lineItemId = (rawLine['item_id']?.toString() ?? '').trim();
            final lineSku = (rawLine['sku']?.toString() ?? '').trim();
            if ((assetItemId.isNotEmpty && lineItemId == assetItemId) ||
                (assetSku.isNotEmpty && lineSku.toUpperCase() == assetSku.toUpperCase())) {
              matchedLine = rawLine;
              break;
            }
          }
        }
      }
      if (isVerify) {
        if (matchedLine == null) {
          _outboundRejectedEpcs.add(cleanEpc);
          HapticFeedback.heavyImpact();
          _showToast('⚠ Cảnh báo: Sản phẩm không thuộc phiếu xuất này');
          return;
        }
        final reqQty = int.tryParse(matchedLine['quantity']?.toString() ?? '0') ?? 0;
        final pickedQty = int.tryParse(matchedLine['picked_quantity']?.toString() ?? '0') ?? 0;
        final takeQty = isBulkAsset
            ? ((reqQty > pickedQty) ? (availQty < (reqQty - pickedQty) ? availQty : (reqQty - pickedQty)) : availQty)
            : 1;
        final nextPicked = pickedQty + takeQty;
        matchedLine['picked_quantity'] = nextPicked;
        final isExcess = reqQty > 0 && nextPicked > reqQty;
        final itemName = matchedLine['item_name']?.toString() ??
            matchedLine['name']?.toString() ??
            (assetName.isNotEmpty ? assetName : assetSku);
        _playFeedback();
        _outboundScannedEpcs.add(cleanEpc);
        _outboundScannedList.insert(0, {
          'epc': cleanEpc,
          'item_id': assetItemId,
          'sku': matchedLine['sku']?.toString() ?? assetSku,
          'name': itemName,
          'quantity': takeQty,
          'is_bulk': isBulkAsset ? 1 : 0,
          'avail_qty': availQty,
          'status': isExcess ? 'EXCESS' : 'MATCH',
        });
        if (isExcess) {
          HapticFeedback.heavyImpact();
          _showToast('⚠ CẢNH BÁO QUÉT THỪA: $itemName ($nextPicked/$reqQty · Thừa ${nextPicked - reqQty})');
        }
      } else {
        final itemName = assetName.isNotEmpty ? assetName : (assetSku.isNotEmpty ? assetSku : 'Sản phẩm');
        _playFeedback();
        _outboundScannedEpcs.add(cleanEpc);
        _outboundScannedList.insert(0, {
          'epc': cleanEpc,
          'item_id': assetItemId,
          'sku': assetSku,
          'name': itemName,
          'quantity': isBulkAsset ? availQty : 1,
          'is_bulk': isBulkAsset ? 1 : 0,
          'avail_qty': availQty,
          'status': 'MATCH',
        });
      }
      _scheduleUiRefresh();
    } else if (_currentIndex == 2) {
      if (_stocktakeScannedEpcs.contains(cleanEpc)) return;
      final known = _knownAssetsByEpc[cleanEpc];
      if (_stocktakeSelectedSku.isNotEmpty) {
        final knownSku = known?['sku']?.toString() ?? '';
        if (known == null || knownSku != _stocktakeSelectedSku) {
          return;
        }
      }
      _playFeedback();
      _stocktakeScannedEpcs.add(cleanEpc);
      String status = 'UNKNOWN';
      String recordedBin = '-';
      String sku = '';
      String name = '';
      if (known != null) {
        sku = known['sku']?.toString() ?? '';
        name = known['name']?.toString() ?? '';
        recordedBin = (known['bin_code']?.toString() ?? '').trim();
        if (recordedBin.isEmpty) recordedBin = '-';
        if (_selectedBin.isEmpty || recordedBin == _selectedBin) {
          status = 'MATCH';
          _stocktakeMatchedCount++;
        } else {
          status = 'MISPLACED';
          _stocktakeMisplacedCount++;
        }
      } else {
        _stocktakeUnknownCount++;
      }
      _stocktakeScannedList.insert(0, {
        'epc': cleanEpc,
        'status': status,
        'bin': recordedBin,
        'sku': sku,
        'name': name,
      });
      _scheduleUiRefresh();
    } else if (_currentIndex == 3) {
      final known = _knownAssetsByEpc[cleanEpc];
      final knownSku = (known?['sku']?.toString() ?? '').trim().toUpperCase();
      final knownName = (known?['name']?.toString() ?? '').trim().toUpperCase();
      final knownBin = (known?['bin_code']?.toString() ?? '').trim();
      final binLabel = knownBin.isEmpty ? 'Chưa gán ô' : knownBin;

      if (_searchTargetEpc.isNotEmpty) {
        bool matched = false;
        if (_searchTargetEpc.startsWith('SKU:')) {
          final targetSku = _searchTargetEpc.substring(4).toUpperCase();
          if (knownSku.isNotEmpty && knownSku == targetSku) {
            matched = true;
          }
        } else if (_searchTargetEpc.startsWith('NAME:')) {
          final targetName = _searchTargetEpc.substring(5).toUpperCase();
          if (knownName.isNotEmpty && knownName == targetName) {
            matched = true;
          }
        } else if (cleanEpc == _searchTargetEpc) {
          matched = true;
        }
        if (matched) {
          _recordSearchMatch(cleanEpc, binLabel, rssi);
        }
      } else if (_selectedSearchKey.isNotEmpty) {
        final knownKey = knownSku.isNotEmpty ? knownSku : knownName;
        if (knownKey.isNotEmpty && knownKey == _selectedSearchKey) {
          _recordSearchMatch(cleanEpc, binLabel, rssi);
        }
      } else {
        _playFeedback();
        _searchLastScannedEpc = cleanEpc;
        _searchQuery = cleanEpc;
        _searchController.text = cleanEpc;
        _scheduleUiRefresh();
      }
    }
  }

  void _recordSearchMatch(String cleanEpc, String binLabel, int? rssi) {
    final isFirstHit = _searchMatchedEpcs.isEmpty;
    if (rssi != null && rssi != 0) {
      _updateGeigerRssi(rssi);
    } else {
      _playFeedback();
      HapticFeedback.heavyImpact();
    }
    _searchLastScannedEpc = cleanEpc;
    if (_searchMatchedEpcs.add(cleanEpc)) {
      _searchMatchedList.insert(0, {'epc': cleanEpc, 'bin': binLabel});
    }
    _scheduleUiRefresh();
    if (isFirstHit) {
      _showToast('Đã tìm thấy thẻ: ${_formatEpc(cleanEpc)}');
    }
  }

  void _refilterStocktakeBySelection() {
    final kept = <Map<String, dynamic>>[];
    final keptEpcs = <String>{};
    int matched = 0;
    int misplaced = 0;
    int unknown = 0;

    for (final entry in _stocktakeScannedList) {
      final epc = entry['epc']?.toString() ?? '';
      if (epc.isEmpty) continue;
      final known = _knownAssetsByEpc[epc];
      if (_stocktakeSelectedSku.isNotEmpty) {
        final knownSku = known?['sku']?.toString() ?? '';
        if (known == null || knownSku != _stocktakeSelectedSku) {
          continue;
        }
      }
      String status = 'UNKNOWN';
      String recordedBin = '-';
      if (known != null) {
        recordedBin = (known['bin_code']?.toString() ?? '').trim();
        if (recordedBin.isEmpty) recordedBin = '-';
        if (_selectedBin.isEmpty || recordedBin == _selectedBin) {
          status = 'MATCH';
          matched++;
        } else {
          status = 'MISPLACED';
          misplaced++;
        }
      } else {
        unknown++;
      }
      keptEpcs.add(epc);
      kept.add({
        'epc': epc,
        'status': status,
        'bin': recordedBin,
        'sku': known?['sku']?.toString() ?? '',
        'name': known?['name']?.toString() ?? '',
      });
    }

    setState(() {
      _stocktakeScannedEpcs
        ..clear()
        ..addAll(keptEpcs);
      _stocktakeScannedList
        ..clear()
        ..addAll(kept);
      _stocktakeMatchedCount = matched;
      _stocktakeMisplacedCount = misplaced;
      _stocktakeUnknownCount = unknown;
    });
  }

  int _computeExpectedStockForStocktake() {
    int count = 0;
    for (final a in _knownAssetsByEpc.values) {
      final aSku = a['sku']?.toString() ?? '';
      final aBin = (a['bin_code']?.toString() ?? '').trim();
      final matchSku = _stocktakeSelectedSku.isEmpty || aSku == _stocktakeSelectedSku;
      final matchBin = _selectedBin.isEmpty || aBin == _selectedBin;
      if (matchSku && matchBin) {
        count++;
      }
    }
    return count;
  }

  void _resetStocktake() {
    setState(() {
      _stocktakeScannedEpcs.clear();
      _stocktakeScannedList.clear();
      _stocktakeMatchedCount = 0;
      _stocktakeMisplacedCount = 0;
      _stocktakeUnknownCount = 0;
    });
    _triggerChannel.invokeMethod('clearTagCache');
  }

  Future<void> _submitStocktake() async {
    if (_stocktakeScannedList.isEmpty) return;
    final res = await _apiPost('/stocktakes', {
      'bin_code': _selectedBin.isEmpty ? null : _selectedBin,
      'sku': _stocktakeSelectedSku.isEmpty ? null : _stocktakeSelectedSku,
      'epcs': _stocktakeScannedList.map((e) => e['epc']?.toString() ?? '').toList(),
    });
    if (res != null && res['success'] == true) {
      final count = _stocktakeScannedList.length;
      final code = res['code']?.toString() ?? '';
      _resetStocktake();
      _showToast('Đã lưu phiếu kiểm kê $code ($count thẻ)');
    } else {
      _showToast('Lỗi lưu phiếu kiểm kê');
    }
  }

  Future<void> _submitInboundTags() async {
    if (_pendingInboundTags.isEmpty) return;
    if (!_inboundIsBulkMode && _selectedItem == null) {
      _showToast('Vui lòng chọn sản phẩm nhập kho');
      return;
    }
    final String binCode = (_inboundIsBulkMode || _selectedBin.isEmpty) ? '' : _selectedBin.trim();
    final Map<String, Map<String, dynamic>> lineGroups = {};
    for (final t in _pendingInboundTags) {
      final epc = (t['epc']?.toString() ?? '').trim().toUpperCase();
      if (epc.isEmpty) continue;
      final itemId = (t['item_id']?.toString() ?? '').isNotEmpty
          ? t['item_id'].toString()
          : (_selectedItem?['id']?.toString() ?? '');
      final sku = (t['sku']?.toString() ?? '').isNotEmpty
          ? t['sku'].toString()
          : (_selectedItem?['sku']?.toString() ?? '');
      final key = '$itemId|$sku|$binCode';
      final grp = lineGroups.putIfAbsent(key, () => {
        'item_id': itemId,
        'sku': sku,
        'bin_id': '',
        'bin_code': binCode,
        'epc_items': <Map<String, dynamic>>[],
      });
      (grp['epc_items'] as List<Map<String, dynamic>>).add({
        'epc': epc,
        'quantity': (t['quantity'] as int?) ?? 1,
        'is_bulk': (t['is_bulk'] as int?) ?? 0,
      });
    }
    if (lineGroups.isEmpty) return;

    final tagCount = _pendingInboundTags.length;
    final staffLabel = _accountFullName.trim();
    final activePo = _selectedInboundPo;
    final String endpoint = activePo != null
        ? '/inbound-orders/${Uri.encodeComponent(activePo['id'].toString())}/receive'
        : '/inbound-receipts';
    final res = await _apiPost(endpoint, {
      'code': '',
      'supplier_id': _selectedSupplier?['id']?.toString() ?? (activePo?['supplier_id']?.toString() ?? ''),
      'supplier_name': _selectedSupplier?['name']?.toString() ?? (activePo?['supplier_name']?.toString() ?? ''),
      'notes': staffLabel.isNotEmpty
          ? (activePo != null ? 'Nhập PO ${activePo['code']} từ PDA · $staffLabel' : 'Nhập kho từ PDA · $staffLabel')
          : (activePo != null ? 'Nhập PO ${activePo['code']} từ PDA' : 'Nhập kho từ PDA'),
      'lines': lineGroups.values.toList(),
    });
    if (res != null && (res['success'] == true || res['status'] == 'ok')) {
      final receiptCode = res['code']?.toString() ?? '';
      final totalItems = (res['total_items'] as num?)?.toInt() ?? tagCount;
      final poStatus = res['order_status']?.toString().toUpperCase() ?? '';
      setState(() {
        _pendingInboundTags.clear();
        _pendingInboundEpcSet.clear();
        _inboundRejectedEpcs.clear();
        if (poStatus == 'COMPLETED') {
          _selectedInboundPo = null;
        }
      });
      _triggerChannel.invokeMethod('clearTagCache');
      await _loadInitialData();
      _showToast(
        activePo != null
            ? (poStatus == 'COMPLETED'
                ? 'Hoàn tất PO ${activePo['code']} ($totalItems SP)'
                : 'Đã nhập $totalItems SP cho PO ${activePo['code']}')
            : (receiptCode.isNotEmpty
                ? 'Đã nhập phiếu $receiptCode ($totalItems SP)'
                : (binCode.isEmpty
                    ? 'Đã nhập kho $totalItems SP (không gán ô kệ)'
                    : 'Đã nhập kho $totalItems SP vào ô $binCode')),
      );
    } else {
      final errMsg = (res is Map ? res['error']?.toString() : null) ?? '';
      _showToast(errMsg.isNotEmpty ? errMsg : 'Lỗi gửi dữ liệu nhập kho');
    }
  }

  void _promptQuantityForBulkTag(int tagIndex) {
    if (_isQtyDialogShowing || !mounted) return;
    if (tagIndex < 0 || tagIndex >= _pendingInboundTags.length) return;
    final tag = _pendingInboundTags[tagIndex];
    final epc = tag['epc']?.toString() ?? '';
    final sku = tag['sku']?.toString() ?? '';
    final name = tag['name']?.toString() ?? '';
    final curQty = (tag['quantity'] as int?) ?? (_inboundBulkQty > 0 ? _inboundBulkQty : 1);
    final subtitle = [sku, name].where((s) => s.isNotEmpty).join(' · ');

    _showEditTagQtyDialog(
      'SL trong thùng (${_formatEpc(epc)})',
      curQty,
      0,
      (newQty) {
        setState(() {
          tag['quantity'] = newQty;
          tag['is_bulk'] = 1;
          _inboundBulkQty = newQty;
          _inboundBulkQtyCtrl.text = newQty.toString();
        });
      },
      subtitle: subtitle.isNotEmpty ? subtitle : null,
    );
  }

  void _showEditTagQtyDialog(
    String title,
    int currentQty,
    int maxQty,
    void Function(int) onSave, {
    String? subtitle,
    VoidCallback? onDismiss,
  }) {
    _isQtyDialogShowing = true;
    final ctrl = TextEditingController(text: currentQty.toString());
    ctrl.selection = TextSelection(baseOffset: 0, extentOffset: ctrl.text.length);

    void submit(BuildContext ctx) {
      final v = int.tryParse(ctrl.text.trim()) ?? currentQty;
      final clamped = maxQty > 0 ? v.clamp(1, maxQty) : (v < 1 ? 1 : v);
      Navigator.pop(ctx);
      onSave(clamped);
    }

    showDialog(
      context: context,
      barrierDismissible: true,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setDlgState) {
          return AlertDialog(
            backgroundColor: AppTokens.surface,
            surfaceTintColor: Colors.transparent,
            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
            titlePadding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
            contentPadding: const EdgeInsets.symmetric(horizontal: 16),
            actionsPadding: const EdgeInsets.fromLTRB(12, 6, 12, 12),
            title: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(
                  title,
                  style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800, color: AppTokens.textMain),
                ),
                if (subtitle != null && subtitle.trim().isNotEmpty) ...[
                  const SizedBox(height: 4),
                  Text(
                    subtitle,
                    style: const TextStyle(fontSize: 12.5, fontWeight: FontWeight.w600, color: AppTokens.textSecondary),
                  ),
                ],
              ],
            ),
            content: SingleChildScrollView(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const SizedBox(height: 4),
                  TextField(
                    controller: ctrl,
                    keyboardType: TextInputType.number,
                    autofocus: true,
                    textAlign: TextAlign.center,
                    style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800, color: AppTokens.primary),
                    decoration: InputDecoration(
                      labelText: maxQty > 0 ? 'Số lượng (tối đa $maxQty)' : 'Số lượng sản phẩm trong thùng',
                      floatingLabelBehavior: FloatingLabelBehavior.always,
                      contentPadding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                      border: const OutlineInputBorder(),
                    ),
                    onSubmitted: (_) => submit(ctx),
                  ),
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 6,
                    runSpacing: 6,
                    children: [1, 5, 10, 50, 100, 300].where((n) => maxQty <= 0 || n <= maxQty).map((val) {
                      return ActionChip(
                        label: Text('+$val', style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700)),
                        padding: const EdgeInsets.symmetric(horizontal: 4, vertical: 0),
                        visualDensity: VisualDensity.compact,
                        onPressed: () {
                          final cur = int.tryParse(ctrl.text.trim()) ?? 0;
                          final next = cur + val;
                          final clamped = maxQty > 0 ? next.clamp(1, maxQty) : next;
                          ctrl.text = clamped.toString();
                          ctrl.selection = TextSelection(baseOffset: 0, extentOffset: ctrl.text.length);
                          setDlgState(() {});
                        },
                      );
                    }).toList(),
                  ),
                ],
              ),
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(ctx),
                child: const Text('Hủy'),
              ),
              ElevatedButton(
                style: _primaryButtonStyle(),
                onPressed: () => submit(ctx),
                child: const Text('Xác nhận'),
              ),
            ],
          );
        },
      ),
    ).then((_) {
      _isQtyDialogShowing = false;
      onDismiss?.call();
    });
  }

  void _resetOutboundScan() {
    setState(() {
      _outboundScannedEpcs.clear();
      _outboundRejectedEpcs.clear();
      _outboundScannedList.clear();
      _recalculateOutboundMatches();
    });
    _triggerChannel.invokeMethod('clearTagCache');
  }

  bool _isGdnVerify(Map<String, dynamic>? gdn) {
    if (gdn == null) return false;
    final mode = (gdn['delivery_mode']?.toString() ?? '').trim().toUpperCase();
    if (mode == 'VERIFY') return true;
    if (mode == 'COUNT') return false;
    final items = gdn['items'];
    return items is List && items.isNotEmpty;
  }

  void _recalculateOutboundMatches() {
    if (_selectedGdn == null) return;
    final isVerify = _isGdnVerify(_selectedGdn);
    if (!isVerify) {
      for (final entry in _outboundScannedList) {
        entry['status'] = 'MATCH';
      }
      return;
    }
    final rawItems = _selectedGdn!['items'];
    if (rawItems is! List) return;
    for (final rawLine in rawItems) {
      if (rawLine is Map) {
        rawLine['picked_quantity'] = 0;
      }
    }
    for (int i = _outboundScannedList.length - 1; i >= 0; i--) {
      final entry = _outboundScannedList[i];
      final epc = entry['epc']?.toString() ?? '';
      final known = _knownAssetsByEpc[epc];
      final assetItemId = (known?['item_id']?.toString() ?? entry['item_id']?.toString() ?? '').trim();
      final assetSku = (known?['sku']?.toString() ?? entry['sku']?.toString() ?? '').trim();
      Map? matchedLine;
      for (final rawLine in rawItems) {
        if (rawLine is Map) {
          final lineItemId = (rawLine['item_id']?.toString() ?? '').trim();
          final lineSku = (rawLine['sku']?.toString() ?? '').trim();
          if ((assetItemId.isNotEmpty && lineItemId == assetItemId) ||
              (assetSku.isNotEmpty && lineSku.toUpperCase() == assetSku.toUpperCase())) {
            matchedLine = rawLine;
            break;
          }
        }
      }
      if (matchedLine != null) {
        final reqQty = int.tryParse(matchedLine['quantity']?.toString() ?? '0') ?? 0;
        final pickedQty = int.tryParse(matchedLine['picked_quantity']?.toString() ?? '0') ?? 0;
        final entryQty = (entry['quantity'] as int?) ?? 1;
        final nextPicked = pickedQty + entryQty;
        matchedLine['picked_quantity'] = nextPicked;
        entry['status'] = (reqQty > 0 && nextPicked > reqQty) ? 'EXCESS' : 'MATCH';
        entry['name'] = matchedLine['item_name']?.toString() ??
            matchedLine['name']?.toString() ??
            entry['name'] ??
            '';
        entry['sku'] = matchedLine['sku']?.toString() ?? assetSku;
      } else {
        entry['status'] = 'WRONG';
      }
    }
  }

  Future<void> _submitOutboundGdn() async {
    if (_selectedGdn == null || _outboundScannedEpcs.isEmpty) return;
    final isVerify = _isGdnVerify(_selectedGdn);
    if (isVerify) {
      final gdnItems = List<Map<String, dynamic>>.from(_selectedGdn!['items'] ?? []);
      int totalReq = 0;
      int totalPicked = 0;
      int totalExcess = 0;
      for (final line in gdnItems) {
        final req = int.tryParse(line['quantity']?.toString() ?? '0') ?? 0;
        final picked = int.tryParse(line['picked_quantity']?.toString() ?? '0') ?? 0;
        totalReq += req;
        totalPicked += picked;
        if (req > 0 && picked > req) {
          totalExcess += (picked - req);
        }
      }
      if (totalExcess > 0) {
        HapticFeedback.heavyImpact();
        showDialog(
          context: context,
          builder: (ctx) => AlertDialog(
            backgroundColor: AppTokens.surface,
            surfaceTintColor: Colors.transparent,
            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
            title: const Row(
              children: [
                Icon(Icons.warning_amber_rounded, color: AppTokens.danger, size: 24),
                SizedBox(width: 8),
                Expanded(
                  child: Text(
                    'Cảnh báo quét thừa!',
                    style: TextStyle(fontSize: 17, fontWeight: FontWeight.w800, color: AppTokens.danger),
                  ),
                ),
              ],
            ),
            content: Text(
              'Đã quét $totalPicked/$totalReq sản phẩm (đang thừa $totalExcess thẻ so với số lượng trên phiếu xuất).\n\nVui lòng xóa bớt thẻ thừa hoặc bấm "Quét lại" để kiểm tra đúng số lượng trước khi xuất kho.',
              style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w600, color: AppTokens.textMain),
            ),
            actions: [
              TextButton(
                onPressed: () {
                  Navigator.pop(ctx);
                  _resetOutboundScan();
                },
                child: const Text(
                  'Quét lại',
                  style: TextStyle(fontSize: 14, fontWeight: FontWeight.w800, color: AppTokens.danger),
                ),
              ),
              ElevatedButton(
                style: ElevatedButton.styleFrom(
                  backgroundColor: AppTokens.primary,
                  foregroundColor: Colors.white,
                  elevation: 0,
                  shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                ),
                onPressed: () => Navigator.pop(ctx),
                child: const Text('Đóng', style: TextStyle(fontSize: 14, fontWeight: FontWeight.w800)),
              ),
            ],
          ),
        );
        return;
      }
    }
    final gdnId = _selectedGdn!['id']?.toString() ?? '';
    final scannedItemsPayload = _outboundScannedList.map((e) => {
      'epc': e['epc']?.toString() ?? '',
      'quantity': (e['quantity'] as int?) ?? 1,
    }).toList();
    final res = await _apiPost('/goods-deliveries/$gdnId/dispatch', {
      'scannedEpcs': _outboundScannedEpcs.toList(),
      'scannedItems': scannedItemsPayload,
    });
    if (res != null && (res['success'] == true || res['status'] == 'ok')) {
      final count = _outboundScannedEpcs.length;
      setState(() {
        _outboundScannedEpcs.clear();
        _outboundRejectedEpcs.clear();
        _outboundScannedList.clear();
      });
      _triggerChannel.invokeMethod('clearTagCache');
      await _loadInitialData();
      _showToast('Đã xuất kho $count thẻ thành công');
    } else {
      final err = res?['error']?.toString();
      _showToast(err != null && err.isNotEmpty ? err : 'Lỗi xác nhận xuất kho');
    }
  }

  void _showAddBinDialog() {
    final codeCtrl = TextEditingController();
    final nameCtrl = TextEditingController();
    showDialog(
      context: context,
      builder: (ctx) => AlertDialog(
        backgroundColor: AppTokens.surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
        title: const Text(
          'Thêm ô kệ mới',
          style: TextStyle(fontSize: 17, fontWeight: FontWeight.w800, color: AppTokens.textMain),
        ),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            TextField(
              controller: codeCtrl,
              textCapitalization: TextCapitalization.characters,
              style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w700, color: AppTokens.textMain),
              decoration: const InputDecoration(
                labelText: 'Mã ô kệ (VD: A-01-01)',
                isDense: true,
              ),
            ),
            const SizedBox(height: 12),
            TextField(
              controller: nameCtrl,
              style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w600, color: AppTokens.textMain),
              decoration: const InputDecoration(
                labelText: 'Tên mô tả (Tùy chọn)',
                isDense: true,
              ),
            ),
          ],
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx),
            child: const Text(
              'Hủy',
              style: TextStyle(fontSize: 14, fontWeight: FontWeight.w700, color: AppTokens.textSecondary),
            ),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppTokens.primary,
              foregroundColor: Colors.white,
              elevation: 0,
              padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 10),
              shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
            ),
            onPressed: () async {
              final code = codeCtrl.text.trim().toUpperCase();
              if (code.isEmpty) return;
              final name = nameCtrl.text.trim().isEmpty ? 'Ô kệ $code' : nameCtrl.text.trim();
              Navigator.pop(ctx);
              final res = await _apiPost('/bins', {'code': code, 'name': name});
              if (res != null && (res['success'] == true || res['status'] == 'ok')) {
                await _loadInitialData();
                if (mounted) setState(() => _selectedBin = code);
                _showToast('Đã tạo ô kệ $code');
              } else {
                _showToast('Không tạo được ô kệ');
              }
            },
            child: const Text('Lưu ô kệ', style: TextStyle(fontSize: 14, fontWeight: FontWeight.w800)),
          ),
        ],
      ),
    );
  }

  String get _accountDisplayName {
    final acc = widget.account;
    if (acc == null) return 'Nhân viên';
    final fn = (acc['full_name']?.toString() ?? '').trim();
    if (fn.isNotEmpty) {
      final parts = fn.split(' ');
      return parts.isNotEmpty ? parts.last : fn;
    }
    final un = (acc['username']?.toString() ?? '').trim();
    return un.isNotEmpty ? un : 'Nhân viên';
  }

  String get _accountFullName {
    final acc = widget.account;
    if (acc == null) return 'Chưa đăng nhập';
    final fn = (acc['full_name']?.toString() ?? '').trim();
    if (fn.isNotEmpty) return fn;
    final un = (acc['username']?.toString() ?? '').trim();
    return un.isNotEmpty ? un : 'Nhân viên kho';
  }

  String get _accountUsername {
    final acc = widget.account;
    return (acc?['username']?.toString() ?? '').trim();
  }

  String get _accountRole {
    final acc = widget.account;
    return (acc?['role']?.toString() ?? 'STAFF').trim().toUpperCase();
  }

  void _showLogoutConfirmDialog() {
    showDialog(
      context: context,
      builder: (ctx) => AlertDialog(
        backgroundColor: AppTokens.surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
        title: const Row(
          children: [
            Icon(Icons.logout_rounded, color: AppTokens.danger, size: 24),
            SizedBox(width: 8),
            Expanded(
              child: Text(
                'Đăng xuất tài khoản?',
                style: TextStyle(fontSize: 17, fontWeight: FontWeight.w800, color: AppTokens.textMain),
              ),
            ),
          ],
        ),
        content: Text(
          'Bạn có chắc chắn muốn đăng xuất khỏi tài khoản $_accountFullName (@$_accountUsername)?',
          style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w600, color: AppTokens.textSecondary),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx),
            child: const Text(
              'Hủy',
              style: TextStyle(fontSize: 14, fontWeight: FontWeight.w700, color: AppTokens.textSecondary),
            ),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppTokens.danger,
              foregroundColor: Colors.white,
              elevation: 0,
              shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
            ),
            onPressed: () {
              Navigator.pop(ctx);
              widget.onLogout?.call();
            },
            child: const Text('Đăng xuất', style: TextStyle(fontSize: 14, fontWeight: FontWeight.w800)),
          ),
        ],
      ),
    );
  }

  void _showToast(String message) {
    if (!mounted) return;
    final now = DateTime.now().millisecondsSinceEpoch;
    if (message == _lastToastMessage && (now - _lastToastTimeMs) < 1800) {
      return;
    }
    _lastToastMessage = message;
    _lastToastTimeMs = now;
    ScaffoldMessenger.of(context)
      ..clearSnackBars()
      ..showSnackBar(
        SnackBar(
          content: Text(
            message,
            style: const TextStyle(fontSize: 14, fontWeight: FontWeight.w700, color: Colors.white),
          ),
          behavior: SnackBarBehavior.floating,
          backgroundColor: AppTokens.headerBg,
          duration: const Duration(milliseconds: 1600),
          margin: const EdgeInsets.all(10),
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
        ),
      );
  }

  BoxDecoration _cardDecoration() {
    return BoxDecoration(
      color: AppTokens.surface,
      borderRadius: BorderRadius.circular(10),
      border: Border.all(color: AppTokens.border, width: 1.2),
    );
  }

  BoxDecoration _fieldBoxDecoration() {
    return BoxDecoration(
      color: AppTokens.surface,
      borderRadius: BorderRadius.circular(8),
      border: Border.all(color: AppTokens.inputBorder, width: 1.5),
    );
  }

  ButtonStyle _primaryButtonStyle() {
    return ElevatedButton.styleFrom(
      backgroundColor: AppTokens.primary,
      foregroundColor: Colors.white,
      disabledBackgroundColor: AppTokens.disabledBg,
      disabledForegroundColor: AppTokens.disabledFg,
      elevation: 0,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
    );
  }

  Widget _buildEmptyScanPrompt(String title) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 12),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(
              width: 52,
              height: 52,
              decoration: BoxDecoration(
                color: _isTriggerActive ? AppTokens.successLight : AppTokens.primaryLight,
                shape: BoxShape.circle,
              ),
              child: Icon(
                Icons.sensors_rounded,
                size: 28,
                color: _isTriggerActive ? AppTokens.success : AppTokens.primary,
              ),
            ),
            const SizedBox(height: 10),
            Text(
              title,
              textAlign: TextAlign.center,
              style: const TextStyle(
                fontSize: 15,
                fontWeight: FontWeight.w800,
                color: AppTokens.textMain,
              ),
            ),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final titles = ['Nhập Kho', 'Xuất Kho', 'Kiểm Kê Kệ', 'Tìm Kiếm Hàng', 'Cài Đặt Thiết Bị'];
    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: const SystemUiOverlayStyle(
        statusBarColor: AppTokens.headerBg,
        statusBarIconBrightness: Brightness.light,
        statusBarBrightness: Brightness.dark,
        systemNavigationBarColor: AppTokens.surface,
        systemNavigationBarIconBrightness: Brightness.dark,
      ),
      child: Scaffold(
      appBar: PreferredSize(
        preferredSize: const Size.fromHeight(54),
        child: Container(
          color: AppTokens.headerBg,
          child: SafeArea(
            bottom: false,
            child: Container(
              height: 54,
              padding: const EdgeInsets.symmetric(horizontal: 12),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      titles[_currentIndex],
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(
                        fontSize: 17.5,
                        fontWeight: FontWeight.w800,
                        letterSpacing: -0.2,
                        color: Colors.white,
                      ),
                    ),
                  ),
                  if (_isTriggerActive) ...[
                    Container(
                      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                      decoration: BoxDecoration(
                        color: const Color(0xFF16A34A),
                        borderRadius: BorderRadius.circular(6),
                      ),
                      child: const Text(
                        'ĐANG ĐỌC',
                        style: TextStyle(
                          fontSize: 11.5,
                          fontWeight: FontWeight.w800,
                          color: Colors.white,
                        ),
                      ),
                    ),
                    const SizedBox(width: 6),
                  ],
                  Material(
                    color: AppTokens.headerSurface,
                    borderRadius: BorderRadius.circular(8),
                    child: InkWell(
                      borderRadius: BorderRadius.circular(8),
                      onTap: () {
                        _checkServerConnection();
                        _loadInitialData();
                        _showToast('Đã đồng bộ dữ liệu');
                      },
                      child: const SizedBox(
                        width: 36,
                        height: 36,
                        child: Icon(Icons.sync_rounded, size: 20, color: Colors.white),
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  InkWell(
                    borderRadius: BorderRadius.circular(99),
                    onTap: () {
                      _syncIpControllersFromUrl(_serverUrl);
                      setState(() => _currentIndex = 4);
                      _syncContinuousScanMode();
                    },
                    child: Container(
                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                      decoration: BoxDecoration(
                        color: _isConnected ? const Color(0xFF14532D) : const Color(0xFF7F1D1D),
                        borderRadius: BorderRadius.circular(99),
                        border: Border.all(
                          color: _isConnected ? const Color(0xFF22C55E) : const Color(0xFFF87171),
                          width: 1.2,
                        ),
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Container(
                            width: 8,
                            height: 8,
                            decoration: BoxDecoration(
                              shape: BoxShape.circle,
                              color: _isConnected ? const Color(0xFF4ADE80) : const Color(0xFFFCA5A5),
                            ),
                          ),
                          const SizedBox(width: 6),
                          Text(
                            _isConnected ? 'Online' : 'Offline',
                            style: const TextStyle(
                              fontSize: 12.5,
                              fontWeight: FontWeight.w800,
                              color: Colors.white,
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                  const SizedBox(width: 6),
                  Material(
                    color: AppTokens.headerSurface,
                    borderRadius: BorderRadius.circular(8),
                    child: InkWell(
                      borderRadius: BorderRadius.circular(8),
                      onTap: _showLogoutConfirmDialog,
                      child: Container(
                        height: 36,
                        padding: const EdgeInsets.symmetric(horizontal: 8),
                        child: Row(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            const Icon(Icons.person_rounded, size: 17, color: Colors.white),
                            const SizedBox(width: 4),
                            ConstrainedBox(
                              constraints: const BoxConstraints(maxWidth: 72),
                              child: Text(
                                _accountDisplayName,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: const TextStyle(
                                  fontSize: 12,
                                  fontWeight: FontWeight.w800,
                                  color: Colors.white,
                                ),
                              ),
                            ),
                            const SizedBox(width: 4),
                            const Icon(Icons.logout_rounded, size: 15, color: Color(0xFFFCA5A5)),
                          ],
                        ),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
      body: IndexedStack(
        index: _currentIndex,
        children: [
          _buildInboundView(),
          _buildOutboundView(),
          _buildStocktakeView(),
          _buildSearchView(),
          _buildSettingsView(),
        ],
      ),
      bottomNavigationBar: Container(
        decoration: const BoxDecoration(
          color: AppTokens.surface,
          border: Border(top: BorderSide(color: AppTokens.border, width: 1.2)),
        ),
        child: SafeArea(
          top: false,
          child: SizedBox(
            height: 60,
            child: Row(
              children: [
                _buildNavItem(0, Icons.south_west_rounded, 'Nhập Kho'),
                _buildNavItem(1, Icons.north_east_rounded, 'Xuất Kho'),
                _buildNavItem(2, Icons.fact_check_outlined, 'Kiểm Kê'),
                _buildNavItem(3, Icons.search_rounded, 'Tìm Kiếm'),
                _buildNavItem(4, Icons.tune_rounded, 'Cài Đặt'),
              ],
            ),
          ),
        ),
      ),
    ),
    );
  }

  Widget _buildNavItem(int index, IconData icon, String label) {
    final active = _currentIndex == index;
    return Expanded(
      child: InkWell(
        onTap: () {
          if (_isTriggerActive) _onTriggerUp();
          _triggerChannel.invokeMethod('clearTagCache');
          setState(() => _currentIndex = index);
          _syncContinuousScanMode();
        },
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 2, vertical: 5),
          child: Container(
            decoration: BoxDecoration(
              color: active ? AppTokens.primaryLight : Colors.transparent,
              borderRadius: BorderRadius.circular(8),
            ),
            child: Column(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                Icon(
                  icon,
                  size: 21,
                  color: active ? AppTokens.primary : AppTokens.navInactive,
                ),
                const SizedBox(height: 2),
                Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 11.5,
                    fontWeight: active ? FontWeight.w800 : FontWeight.w700,
                    color: active ? AppTokens.primaryDark : AppTokens.navInactive,
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }

  String _supplierDisplayText(Map<String, dynamic>? sup) {
    if (sup == null) return '';
    final code = (sup['code']?.toString() ?? '').trim();
    final name = (sup['name']?.toString() ?? '').trim();
    if (code.isNotEmpty && name.isNotEmpty) return '$code · $name';
    return name.isNotEmpty ? name : code;
  }

  Future<void> _showSupplierPickerDialog() async {
    final searchCtrl = TextEditingController();
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppTokens.surface,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(16)),
      ),
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setSheetState) {
          final q = searchCtrl.text.trim().toLowerCase();
          final filtered = _suppliersList.where((s) {
            if (q.isEmpty) return true;
            final code = (s['code']?.toString() ?? '').toLowerCase();
            final name = (s['name']?.toString() ?? '').toLowerCase();
            final phone = (s['phone']?.toString() ?? '').toLowerCase();
            return code.contains(q) || name.contains(q) || phone.contains(q);
          }).toList();
          final bottomInset = MediaQuery.of(ctx).viewInsets.bottom;
          return Padding(
            padding: EdgeInsets.fromLTRB(14, 14, 14, 14 + bottomInset),
            child: ConstrainedBox(
              constraints: BoxConstraints(
                maxHeight: MediaQuery.of(ctx).size.height * 0.7,
              ),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  const Text(
                    'Chọn nhà cung cấp',
                    style: TextStyle(fontSize: 16, fontWeight: FontWeight.w900, color: AppTokens.textMain),
                  ),
                  const SizedBox(height: 10),
                  SizedBox(
                    height: 42,
                    child: TextField(
                      controller: searchCtrl,
                      autofocus: true,
                      style: const TextStyle(fontSize: 14, fontWeight: FontWeight.w700, color: AppTokens.textMain),
                      decoration: InputDecoration(
                        hintText: 'Nhập mã, tên hoặc SĐT nhà cung cấp...',
                        prefixIcon: const Icon(Icons.search_rounded, size: 20),
                        suffixIcon: searchCtrl.text.isNotEmpty
                            ? IconButton(
                                icon: const Icon(Icons.close_rounded, size: 18),
                                onPressed: () {
                                  searchCtrl.clear();
                                  setSheetState(() {});
                                },
                              )
                            : null,
                        contentPadding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                        isDense: true,
                      ),
                      onChanged: (_) => setSheetState(() {}),
                    ),
                  ),
                  const SizedBox(height: 10),
                  Flexible(
                    child: ListView.separated(
                      shrinkWrap: true,
                      itemCount: filtered.length + 1,
                      separatorBuilder: (_, _) => const SizedBox(height: 6),
                      itemBuilder: (_, idx) {
                        if (idx == 0) {
                          final isNone = _selectedSupplier == null;
                          return InkWell(
                            borderRadius: BorderRadius.circular(8),
                            onTap: () {
                              setState(() => _selectedSupplier = null);
                              Navigator.pop(ctx);
                            },
                            child: Container(
                              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                              decoration: BoxDecoration(
                                color: isNone ? AppTokens.primaryLight : AppTokens.surfaceHeader,
                                borderRadius: BorderRadius.circular(8),
                                border: Border.all(
                                  color: isNone ? AppTokens.primary : AppTokens.border,
                                  width: isNone ? 1.4 : 1,
                                ),
                              ),
                              child: Row(
                                children: [
                                  Icon(
                                    isNone ? Icons.radio_button_checked_rounded : Icons.radio_button_off_rounded,
                                    size: 18,
                                    color: isNone ? AppTokens.primary : AppTokens.textHint,
                                  ),
                                  const SizedBox(width: 8),
                                  const Text(
                                    'Không chọn nhà cung cấp',
                                    style: TextStyle(fontSize: 13.5, fontWeight: FontWeight.w700, color: AppTokens.textHint),
                                  ),
                                ],
                              ),
                            ),
                          );
                        }
                        final sup = filtered[idx - 1];
                        final sid = sup['id']?.toString() ?? '';
                        final phone = (sup['phone']?.toString() ?? '').trim();
                        final isSel = (_selectedSupplier?['id']?.toString() ?? '') == sid;
                        return InkWell(
                          borderRadius: BorderRadius.circular(8),
                          onTap: () {
                            setState(() => _selectedSupplier = sup);
                            Navigator.pop(ctx);
                          },
                          child: Container(
                            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                            decoration: BoxDecoration(
                              color: isSel ? AppTokens.primaryLight : AppTokens.surfaceHeader,
                              borderRadius: BorderRadius.circular(8),
                              border: Border.all(
                                color: isSel ? AppTokens.primary : AppTokens.border,
                                width: isSel ? 1.4 : 1,
                              ),
                            ),
                            child: Row(
                              children: [
                                Icon(
                                  isSel ? Icons.radio_button_checked_rounded : Icons.radio_button_off_rounded,
                                  size: 18,
                                  color: isSel ? AppTokens.primary : AppTokens.textHint,
                                ),
                                const SizedBox(width: 8),
                                Expanded(
                                  child: Column(
                                    crossAxisAlignment: CrossAxisAlignment.start,
                                    children: [
                                      Text(
                                        _supplierDisplayText(sup),
                                        maxLines: 1,
                                        overflow: TextOverflow.ellipsis,
                                        style: TextStyle(
                                          fontSize: 14,
                                          fontWeight: FontWeight.w800,
                                          color: isSel ? AppTokens.primaryDark : AppTokens.textMain,
                                        ),
                                      ),
                                      if (phone.isNotEmpty)
                                        Text(
                                          phone,
                                          style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w600, color: AppTokens.textHint),
                                        ),
                                    ],
                                  ),
                                ),
                              ],
                            ),
                          ),
                        );
                      },
                    ),
                  ),
                ],
              ),
            ),
          );
        },
      ),
    );
    searchCtrl.dispose();
  }

  Widget _buildInboundView() {
    return Padding(
      padding: const EdgeInsets.all(10),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Container(
            margin: const EdgeInsets.only(bottom: 8),
            padding: const EdgeInsets.all(4),
            decoration: BoxDecoration(
              color: AppTokens.surface,
              borderRadius: BorderRadius.circular(10),
              border: Border.all(color: AppTokens.border, width: 1),
            ),
            child: Row(
              children: [
                Expanded(
                  child: InkWell(
                    borderRadius: BorderRadius.circular(7),
                    onTap: () {
                      setState(() {
                        _inboundIsBulkMode = false;
                        _inboundBulkQty = 1;
                        _inboundBulkQtyCtrl.text = '1';
                      });
                      _syncBarcodeTriggerMode();
                    },
                    child: Container(
                      padding: const EdgeInsets.symmetric(vertical: 8),
                      decoration: BoxDecoration(
                        color: !_inboundIsBulkMode ? AppTokens.primary : Colors.transparent,
                        borderRadius: BorderRadius.circular(7),
                      ),
                      alignment: Alignment.center,
                      child: Text(
                        'Nhập RFID',
                        style: TextStyle(
                          fontSize: 13,
                          fontWeight: FontWeight.w800,
                          color: !_inboundIsBulkMode ? Colors.white : AppTokens.textSecondary,
                        ),
                      ),
                    ),
                  ),
                ),
                const SizedBox(width: 4),
                Expanded(
                  child: InkWell(
                    borderRadius: BorderRadius.circular(7),
                    onTap: () {
                      setState(() {
                        _inboundIsBulkMode = true;
                        if (_inboundBulkQty <= 1) {
                          _inboundBulkQty = 10;
                          _inboundBulkQtyCtrl.text = '10';
                        }
                      });
                      _syncBarcodeTriggerMode();
                    },
                    child: Container(
                      padding: const EdgeInsets.symmetric(vertical: 8),
                      decoration: BoxDecoration(
                        color: _inboundIsBulkMode ? AppTokens.primary : Colors.transparent,
                        borderRadius: BorderRadius.circular(7),
                      ),
                      alignment: Alignment.center,
                      child: Text(
                        'Nhập Barcode',
                        style: TextStyle(
                          fontSize: 13,
                          fontWeight: FontWeight.w800,
                          color: _inboundIsBulkMode ? Colors.white : AppTokens.textSecondary,
                        ),
                      ),
                    ),
                  ),
                ),
              ],
            ),
          ),
          Container(
            margin: const EdgeInsets.only(bottom: 8),
            padding: const EdgeInsets.all(10),
            decoration: _cardDecoration(),
            child: Column(
              children: [
                Row(
                  children: [
                    const SizedBox(
                      width: 68,
                      child: Text(
                        'Nhà CC',
                        style: TextStyle(
                          fontSize: 13.5,
                          fontWeight: FontWeight.w700,
                          color: AppTokens.textSecondary,
                        ),
                      ),
                    ),
                    Expanded(
                      child: InkWell(
                        borderRadius: BorderRadius.circular(8),
                        onTap: _showSupplierPickerDialog,
                        child: Container(
                          height: 42,
                          padding: const EdgeInsets.symmetric(horizontal: 10),
                          decoration: _fieldBoxDecoration(),
                          child: Row(
                            children: [
                              Expanded(
                                child: Text(
                                  _selectedSupplier != null
                                      ? _supplierDisplayText(_selectedSupplier)
                                      : 'Tìm & chọn nhà cung cấp...',
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: TextStyle(
                                    fontSize: 14,
                                    fontWeight: _selectedSupplier != null ? FontWeight.w800 : FontWeight.w600,
                                    color: _selectedSupplier != null ? AppTokens.textMain : AppTokens.textHint,
                                  ),
                                ),
                              ),
                              if (_selectedSupplier != null)
                                InkWell(
                                  onTap: () => setState(() => _selectedSupplier = null),
                                  child: const Padding(
                                    padding: EdgeInsets.symmetric(horizontal: 4),
                                    child: Icon(Icons.close_rounded, size: 18, color: AppTokens.textHint),
                                  ),
                                ),
                              const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppTokens.textMain),
                            ],
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
                if (!_inboundIsBulkMode) ...[
                  const SizedBox(height: 8),
                  Row(
                    children: [
                      const SizedBox(
                        width: 68,
                        child: Text(
                          'Đơn PO',
                          style: TextStyle(
                            fontSize: 13.5,
                            fontWeight: FontWeight.w700,
                            color: AppTokens.textSecondary,
                          ),
                        ),
                      ),
                      Expanded(
                        child: Container(
                          height: 42,
                          padding: const EdgeInsets.symmetric(horizontal: 10),
                          decoration: _fieldBoxDecoration(),
                          child: DropdownButtonHideUnderline(
                            child: DropdownButton<String>(
                              isExpanded: true,
                              icon: const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppTokens.textMain),
                              value: _selectedInboundPo != null &&
                                      _inboundOrdersList.any((p) => p['id'] == _selectedInboundPo!['id'])
                                  ? _selectedInboundPo!['id']?.toString()
                                  : '',
                              items: [
                                const DropdownMenuItem<String>(
                                  value: '',
                                  child: Text(
                                    'Nhập tự do (không theo PO)',
                                    style: TextStyle(
                                      fontSize: 13.5,
                                      fontWeight: FontWeight.w600,
                                      color: AppTokens.textHint,
                                    ),
                                  ),
                                ),
                                ..._inboundOrdersList.map((po) {
                                  final id = po['id']?.toString() ?? '';
                                  final poCode = po['code']?.toString() ?? '';
                                  final rec = (po['total_received'] as num?)?.toInt() ?? 0;
                                  final req = (po['total_required'] as num?)?.toInt() ?? 0;
                                  return DropdownMenuItem<String>(
                                    value: id,
                                    child: Text(
                                      '$poCode ($rec/$req SP)',
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                      style: const TextStyle(
                                        fontSize: 13.5,
                                        fontWeight: FontWeight.w800,
                                        color: AppTokens.primaryDark,
                                      ),
                                    ),
                                  );
                                }),
                              ],
                              onChanged: (val) {
                                setState(() {
                                  if (val == null || val.isEmpty) {
                                    _selectedInboundPo = null;
                                  } else {
                                    final found = _inboundOrdersList.where((p) => p['id']?.toString() == val).toList();
                                    _selectedInboundPo = found.isNotEmpty ? found.first : null;
                                    final poItems = (_selectedInboundPo?['items'] as List?) ?? [];
                                    if (poItems.isNotEmpty) {
                                      final firstUnfinished = poItems.firstWhere(
                                        (pi) => ((pi['received_qty'] as num?)?.toInt() ?? 0) < ((pi['required_qty'] as num?)?.toInt() ?? 1),
                                        orElse: () => poItems.first,
                                      );
                                      final targetSku = (firstUnfinished['sku']?.toString() ?? '').trim().toUpperCase();
                                      final matched = _itemsList.where((it) => (it['sku']?.toString() ?? '').trim().toUpperCase() == targetSku).toList();
                                      if (matched.isNotEmpty) _selectedItem = matched.first;
                                    }
                                  }
                                });
                              },
                            ),
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      SizedBox(
                        height: 42,
                        width: 42,
                        child: OutlinedButton(
                          style: OutlinedButton.styleFrom(
                            padding: EdgeInsets.zero,
                            side: const BorderSide(color: AppTokens.border, width: 1.2),
                            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                          ),
                          onPressed: () async {
                            await _loadInitialData();
                            _showToast('Đã tải ${_inboundOrdersList.length} đơn PO chờ nhập');
                          },
                          child: const Icon(Icons.refresh_rounded, size: 20, color: AppTokens.textMain),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                  Row(
                    children: [
                      const SizedBox(
                        width: 68,
                        child: Text(
                          'Ô kệ',
                          style: TextStyle(
                            fontSize: 13.5,
                            fontWeight: FontWeight.w700,
                            color: AppTokens.textSecondary,
                          ),
                        ),
                      ),
                      Expanded(
                        child: Container(
                          height: 42,
                          padding: const EdgeInsets.symmetric(horizontal: 10),
                          decoration: _fieldBoxDecoration(),
                          child: DropdownButtonHideUnderline(
                            child: DropdownButton<String>(
                              isExpanded: true,
                              icon: const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppTokens.textMain),
                              value: _binsList.contains(_selectedBin) ? _selectedBin : '',
                              items: [
                                const DropdownMenuItem<String>(
                                  value: '',
                                  child: Text(
                                    'Không chọn ô kệ',
                                    style: TextStyle(
                                      fontSize: 14,
                                      fontWeight: FontWeight.w600,
                                      color: AppTokens.textHint,
                                    ),
                                  ),
                                ),
                                ..._binsList.map((b) => DropdownMenuItem<String>(
                                      value: b,
                                      child: Text(
                                        b,
                                        style: const TextStyle(
                                          fontSize: 14.5,
                                          fontWeight: FontWeight.w800,
                                          color: AppTokens.textMain,
                                        ),
                                      ),
                                    )),
                              ],
                              onChanged: (v) {
                                setState(() => _selectedBin = v ?? '');
                              },
                            ),
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      SizedBox(
                        height: 42,
                        child: OutlinedButton(
                          style: OutlinedButton.styleFrom(
                            backgroundColor: AppTokens.primaryLight,
                            padding: const EdgeInsets.symmetric(horizontal: 12),
                            side: const BorderSide(color: AppTokens.primary, width: 1.4),
                            shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                          ),
                          onPressed: _showAddBinDialog,
                          child: const Text(
                            '+ Ô',
                            style: TextStyle(
                              fontSize: 13.5,
                              fontWeight: FontWeight.w800,
                              color: AppTokens.primaryDark,
                            ),
                          ),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                  Row(
                    children: [
                      const SizedBox(
                        width: 68,
                        child: Text(
                          'Sản phẩm',
                          style: TextStyle(
                            fontSize: 13.5,
                            fontWeight: FontWeight.w700,
                            color: AppTokens.textSecondary,
                          ),
                        ),
                      ),
                      Expanded(
                        child: Container(
                          height: 42,
                          padding: const EdgeInsets.symmetric(horizontal: 10),
                          decoration: _fieldBoxDecoration(),
                          child: DropdownButtonHideUnderline(
                            child: DropdownButton<String>(
                              isExpanded: true,
                              icon: const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppTokens.textMain),
                              hint: const Text(
                                'Chọn sản phẩm...',
                                style: TextStyle(
                                  fontSize: 14,
                                  fontWeight: FontWeight.w600,
                                  color: AppTokens.textHint,
                                ),
                              ),
                              value: _selectedItem?['sku']?.toString(),
                              items: _itemsList.map((it) {
                                final sku = it['sku']?.toString() ?? '';
                                final name = it['name']?.toString() ?? '';
                                return DropdownMenuItem<String>(
                                  value: sku,
                                  child: Text(
                                    '$sku · $name',
                                    maxLines: 1,
                                    overflow: TextOverflow.ellipsis,
                                    style: const TextStyle(
                                      fontSize: 14,
                                      fontWeight: FontWeight.w700,
                                      color: AppTokens.textMain,
                                    ),
                                  ),
                                );
                              }).toList(),
                              onChanged: (sku) {
                                final found = _itemsList.where((it) => it['sku']?.toString() == sku).toList();
                                if (found.isNotEmpty) setState(() => _selectedItem = found.first);
                              },
                            ),
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
              ],
            ),
          ),
          const SizedBox(height: 8),
          Expanded(
            child: Container(
              clipBehavior: Clip.antiAlias,
              decoration: _cardDecoration(),
              child: Column(
                children: [
                  Container(
                    height: 40,
                    padding: const EdgeInsets.symmetric(horizontal: 12),
                    decoration: const BoxDecoration(
                      color: AppTokens.surfaceHeader,
                      border: Border(bottom: BorderSide(color: AppTokens.border, width: 1.2)),
                    ),
                    child: Row(
                      children: [
                        Expanded(
                          child: Builder(
                            builder: (_) {
                              final totalQty = _pendingInboundTags.fold<int>(
                                0,
                                (sum, t) => sum + ((t['quantity'] as int?) ?? 1),
                              );
                              return Text(
                                'Sản phẩm đã quét ($totalQty)',
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: const TextStyle(
                                  fontSize: 14,
                                  fontWeight: FontWeight.w800,
                                  color: AppTokens.textMain,
                                ),
                              );
                            },
                          ),
                        ),
                        if (_pendingInboundTags.isNotEmpty)
                          InkWell(
                            onTap: () {
                              setState(() {
                                _pendingInboundTags.clear();
                                _pendingInboundEpcSet.clear();
                                _inboundRejectedEpcs.clear();
                              });
                              _triggerChannel.invokeMethod('clearTagCache');
                            },
                            child: const Padding(
                              padding: EdgeInsets.symmetric(horizontal: 4, vertical: 4),
                              child: Text(
                                'Xóa hết',
                                style: TextStyle(
                                  fontSize: 13,
                                  color: AppTokens.danger,
                                  fontWeight: FontWeight.w800,
                                ),
                              ),
                            ),
                          ),
                      ],
                    ),
                  ),
                  if (_inboundIsBulkMode)
                    Container(
                      padding: const EdgeInsets.fromLTRB(12, 8, 12, 8),
                      decoration: const BoxDecoration(
                        color: AppTokens.surface,
                        border: Border(bottom: BorderSide(color: AppTokens.border, width: 1)),
                      ),
                      child: SizedBox(
                        height: 38,
                        child: TextField(
                          controller: _inboundBulkBarcodeCtrl,
                          style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w700),
                          decoration: const InputDecoration(
                            hintText: 'Quét mã Barcode thùng rồi nhập số lượng...',
                            hintStyle: TextStyle(fontSize: 12.5, color: AppTokens.textSecondary),
                            prefixIcon: Icon(Icons.qr_code_scanner_rounded, size: 18),
                            contentPadding: EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                            border: OutlineInputBorder(),
                          ),
                          onSubmitted: (val) {
                            final bc = val.trim();
                            _inboundBulkBarcodeCtrl.clear();
                            if (bc.length >= 3) {
                              _processIncomingEpc(bc, fromUhf: false);
                            } else if (bc.isNotEmpty) {
                              _showToast('Mã Barcode tối thiểu 3 ký tự');
                            }
                          },
                        ),
                      ),
                    ),
                  Expanded(
                    child: _selectedInboundPo != null
                        ? Builder(
                            builder: (_) {
                              final poItems = (_selectedInboundPo!['items'] as List?) ?? [];
                              if (poItems.isEmpty) {
                                return _buildEmptyScanPrompt('Đơn PO chưa có dòng sản phẩm nào');
                              }
                              final pendingBySku = <String, int>{};
                              for (final t in _pendingInboundTags) {
                                final s = (t['sku']?.toString() ?? '').trim().toUpperCase();
                                if (s.isNotEmpty) {
                                  pendingBySku[s] = (pendingBySku[s] ?? 0) + ((t['quantity'] as int?) ?? 1);
                                }
                              }
                              return ListView.separated(
                                itemCount: poItems.length,
                                separatorBuilder: (_, _) => const Divider(height: 1, thickness: 1, color: AppTokens.border),
                                itemBuilder: (ctx, idx) {
                                  final pi = poItems[idx] as Map;
                                  final sku = (pi['sku']?.toString() ?? '').trim();
                                  final skuKey = sku.toUpperCase();
                                  final name = (pi['name']?.toString() ?? '').trim();
                                  final req = (pi['required_qty'] as num?)?.toInt() ?? 1;
                                  final prevRec = (pi['received_qty'] as num?)?.toInt() ?? 0;
                                  final curScan = pendingBySku[skuKey] ?? 0;
                                  final totalGot = prevRec + curScan;
                                  final isSelected = (_selectedItem?['sku']?.toString() ?? '').trim().toUpperCase() == skuKey;
                                  final isOver = totalGot > req;
                                  final isDone = totalGot == req;
                                  final fg = isOver
                                      ? AppTokens.danger
                                      : (isDone ? AppTokens.success : AppTokens.primary);
                                  final bg = isOver
                                      ? AppTokens.dangerLight
                                      : (isDone ? AppTokens.successLight : AppTokens.primaryLight);
                                  return InkWell(
                                    onTap: () {
                                      final matched = _itemsList.where((it) => (it['sku']?.toString() ?? '').trim().toUpperCase() == skuKey).toList();
                                      if (matched.isNotEmpty) {
                                        setState(() => _selectedItem = matched.first);
                                      }
                                    },
                                    child: Container(
                                      color: isSelected ? AppTokens.primaryLight.withValues(alpha: 0.35) : Colors.transparent,
                                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 9),
                                      child: Row(
                                        children: [
                                          Expanded(
                                            child: Column(
                                              crossAxisAlignment: CrossAxisAlignment.start,
                                              children: [
                                                Text(
                                                  name.isNotEmpty ? name : sku,
                                                  maxLines: 2,
                                                  overflow: TextOverflow.ellipsis,
                                                  style: const TextStyle(
                                                    fontSize: 14,
                                                    fontWeight: FontWeight.w800,
                                                    color: AppTokens.textMain,
                                                  ),
                                                ),
                                                const SizedBox(height: 2),
                                                Text(
                                                  isSelected ? 'SKU: $sku · Đang chọn quét' : 'SKU: $sku · Chạm để chọn',
                                                  maxLines: 1,
                                                  overflow: TextOverflow.ellipsis,
                                                  style: TextStyle(
                                                    fontSize: 12,
                                                    fontWeight: FontWeight.w700,
                                                    color: isSelected ? AppTokens.primary : AppTokens.textHint,
                                                  ),
                                                ),
                                              ],
                                            ),
                                          ),
                                          const SizedBox(width: 8),
                                          Container(
                                            padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
                                            decoration: BoxDecoration(
                                              color: bg,
                                              borderRadius: BorderRadius.circular(6),
                                              border: Border.all(color: fg.withValues(alpha: 0.4)),
                                            ),
                                            child: Text(
                                              '$totalGot/$req SP',
                                              style: TextStyle(fontSize: 12.5, fontWeight: FontWeight.w900, color: fg),
                                            ),
                                          ),
                                        ],
                                      ),
                                    ),
                                  );
                                },
                              );
                            },
                          )
                        : _pendingInboundTags.isEmpty
                        ? _buildEmptyScanPrompt(_inboundIsBulkMode ? 'Bóp cò để bật quét Barcode trên thùng hàng' : 'Giữ cò súng để đọc thẻ RFID')
                        : Builder(
                            builder: (_) {
                              final grouped = <String, Map<String, dynamic>>{};
                              final order = <String>[];
                              for (var i = 0; i < _pendingInboundTags.length; i++) {
                                final tag = _pendingInboundTags[i];
                                final itemId = (tag['item_id']?.toString() ?? '').trim();
                                final sku = (tag['sku']?.toString() ?? '').trim();
                                final name = (tag['name']?.toString() ?? '').trim();
                                final qty = (tag['quantity'] as int?) ?? 1;
                                final isBulk = ((tag['is_bulk'] as int?) ?? 0) == 1 || qty > 1;
                                final key = itemId.isNotEmpty
                                    ? itemId
                                    : (sku.isNotEmpty ? sku : (tag['epc']?.toString() ?? '$i'));
                                final grp = grouped.putIfAbsent(key, () {
                                  order.add(key);
                                  return {
                                    'key': key,
                                    'sku': sku,
                                    'name': name.isNotEmpty ? name : (sku.isNotEmpty ? sku : 'Sản phẩm'),
                                    'qty': 0,
                                    'tagCount': 0,
                                    'hasBulk': false,
                                    'lastBulkIdx': -1,
                                    'epcs': <String>[],
                                  };
                                });
                                grp['qty'] = (grp['qty'] as int) + qty;
                                grp['tagCount'] = (grp['tagCount'] as int) + 1;
                                if (isBulk) {
                                  grp['hasBulk'] = true;
                                  if ((grp['lastBulkIdx'] as int) < 0) grp['lastBulkIdx'] = i;
                                }
                                final epc = tag['epc']?.toString() ?? '';
                                if (epc.isNotEmpty) (grp['epcs'] as List<String>).add(epc);
                              }
                              return ListView.separated(
                                itemCount: order.length,
                                separatorBuilder: (_, _) => const Divider(height: 1, thickness: 1, color: AppTokens.border),
                                itemBuilder: (ctx, idx) {
                                  final grp = grouped[order[idx]]!;
                                  final sku = grp['sku'] as String;
                                  final name = grp['name'] as String;
                                  final qty = grp['qty'] as int;
                                  final hasBulk = grp['hasBulk'] as bool;
                                  final lastBulkIdx = grp['lastBulkIdx'] as int;
                                  final groupEpcs = grp['epcs'] as List<String>;
                                  return Padding(
                                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 9),
                                    child: Row(
                                      children: [
                                        Expanded(
                                          child: Column(
                                            crossAxisAlignment: CrossAxisAlignment.start,
                                            children: [
                                              Text(
                                                name,
                                                maxLines: 2,
                                                overflow: TextOverflow.ellipsis,
                                                style: const TextStyle(
                                                  fontSize: 14,
                                                  fontWeight: FontWeight.w800,
                                                  color: AppTokens.textMain,
                                                ),
                                              ),
                                              if (sku.isNotEmpty) ...[
                                                const SizedBox(height: 2),
                                                Text(
                                                  'SKU: $sku',
                                                  maxLines: 1,
                                                  overflow: TextOverflow.ellipsis,
                                                  style: const TextStyle(
                                                    fontSize: 12,
                                                    fontWeight: FontWeight.w700,
                                                    color: AppTokens.textHint,
                                                  ),
                                                ),
                                              ],
                                            ],
                                          ),
                                        ),
                                        const SizedBox(width: 8),
                                        InkWell(
                                          onTap: hasBulk && lastBulkIdx >= 0
                                              ? () => _promptQuantityForBulkTag(lastBulkIdx)
                                              : null,
                                          child: Container(
                                            padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
                                            decoration: BoxDecoration(
                                              color: AppTokens.successLight,
                                              borderRadius: BorderRadius.circular(6),
                                              border: Border.all(color: AppTokens.success.withValues(alpha: 0.4)),
                                            ),
                                            child: Row(
                                              mainAxisSize: MainAxisSize.min,
                                              children: [
                                                Text(
                                                  '$qty sản phẩm',
                                                  style: const TextStyle(
                                                    fontSize: 12.5,
                                                    fontWeight: FontWeight.w900,
                                                    color: AppTokens.success,
                                                  ),
                                                ),
                                                if (hasBulk) ...[
                                                  const SizedBox(width: 4),
                                                  const Icon(Icons.edit_outlined, size: 13, color: AppTokens.success),
                                                ],
                                              ],
                                            ),
                                          ),
                                        ),
                                        InkWell(
                                          onTap: () {
                                            final removeSet = groupEpcs.toSet();
                                            setState(() {
                                              _pendingInboundEpcSet.removeAll(removeSet);
                                              _pendingInboundTags.removeWhere(
                                                (t) => removeSet.contains(t['epc']?.toString() ?? ''),
                                              );
                                            });
                                          },
                                          child: const Padding(
                                            padding: EdgeInsets.only(left: 8, top: 4, bottom: 4),
                                            child: Icon(Icons.close_rounded, size: 19, color: AppTokens.textSecondary),
                                          ),
                                        ),
                                      ],
                                    ),
                                  );
                                },
                              );
                            },
                          ),
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 8),
          SizedBox(
            height: 48,
            child: ElevatedButton(
              style: _primaryButtonStyle(),
              onPressed: _pendingInboundTags.isEmpty ? null : _submitInboundTags,
              child: Text(
                'Xác nhận nhập (${_pendingInboundTags.fold<int>(0, (sum, t) => sum + ((t['quantity'] as int?) ?? 1))})',
                style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w800),
              ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildOutboundView() {
    final isVerify = _isGdnVerify(_selectedGdn);
    final gdnItems = List<Map<String, dynamic>>.from(_selectedGdn?['items'] ?? []);
    int totalReq = 0;
    int totalPicked = 0;
    int totalExcess = 0;
    if (isVerify) {
      for (final line in gdnItems) {
        final req = int.tryParse(line['quantity']?.toString() ?? '0') ?? 0;
        final picked = int.tryParse(line['picked_quantity']?.toString() ?? '0') ?? 0;
        totalReq += req;
        totalPicked += picked;
        if (req > 0 && picked > req) {
          totalExcess += (picked - req);
        }
      }
    }
    final Map<String, Map<String, dynamic>> freeGroups = {};
    if (!isVerify) {
      for (final tag in _outboundScannedList) {
        final sku = (tag['sku']?.toString() ?? '').trim();
        final name = (tag['name']?.toString() ?? 'Sản phẩm').trim();
        final key = sku.isNotEmpty ? sku : name;
        if (!freeGroups.containsKey(key)) {
          freeGroups[key] = {
            'sku': sku,
            'name': name,
            'picked': 0,
          };
        }
        freeGroups[key]!['picked'] = (freeGroups[key]!['picked'] as int) + 1;
      }
    }
    final freeGroupList = freeGroups.values.toList();
    return Padding(
      padding: const EdgeInsets.all(10),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Container(
            padding: const EdgeInsets.all(10),
            decoration: _cardDecoration(),
            child: Row(
              children: [
                const SizedBox(
                  width: 72,
                  child: Text(
                    'Phiếu xuất',
                    style: TextStyle(
                      fontSize: 13.5,
                      fontWeight: FontWeight.w700,
                      color: AppTokens.textSecondary,
                    ),
                  ),
                ),
                Expanded(
                  child: Container(
                    height: 42,
                    padding: const EdgeInsets.symmetric(horizontal: 10),
                    decoration: _fieldBoxDecoration(),
                    child: DropdownButtonHideUnderline(
                      child: DropdownButton<String>(
                        isExpanded: true,
                        icon: const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppTokens.textMain),
                        hint: const Text(
                          'Chưa có phiếu xuất',
                          style: TextStyle(
                            fontSize: 14,
                            fontWeight: FontWeight.w600,
                            color: AppTokens.textHint,
                          ),
                        ),
                        value: _selectedGdn?['id']?.toString(),
                        items: _gdnList.map((g) {
                          final id = g['id']?.toString() ?? '';
                          final code = g['code']?.toString() ?? id;
                          final isGdnV = _isGdnVerify(g);
                          return DropdownMenuItem<String>(
                            value: id,
                            child: Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    code,
                                    overflow: TextOverflow.ellipsis,
                                    style: const TextStyle(
                                      fontSize: 14.5,
                                      fontWeight: FontWeight.w800,
                                      color: AppTokens.textMain,
                                    ),
                                  ),
                                ),
                                Container(
                                  padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
                                  decoration: BoxDecoration(
                                    color: isGdnV ? AppTokens.primaryLight : AppTokens.successLight,
                                    borderRadius: BorderRadius.circular(4),
                                  ),
                                  child: Text(
                                    isGdnV ? 'Theo ds' : 'Tự do',
                                    style: TextStyle(
                                      fontSize: 11,
                                      fontWeight: FontWeight.w800,
                                      color: isGdnV ? AppTokens.primaryDark : AppTokens.success,
                                    ),
                                  ),
                                ),
                              ],
                            ),
                          );
                        }).toList(),
                        onChanged: (id) {
                          final found = _gdnList.where((g) => g['id']?.toString() == id).toList();
                          if (found.isNotEmpty) {
                            setState(() {
                              _selectedGdn = found.first;
                              _outboundScannedEpcs.clear();
                              _outboundRejectedEpcs.clear();
                              _outboundScannedList.clear();
                              _recalculateOutboundMatches();
                            });
                            _triggerChannel.invokeMethod('clearTagCache');
                          }
                        },
                      ),
                    ),
                  ),
                ),
              ],
            ),
          ),
          if (totalExcess > 0) ...[
            const SizedBox(height: 8),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
              decoration: BoxDecoration(
                color: AppTokens.dangerLight,
                borderRadius: BorderRadius.circular(10),
                border: Border.all(color: AppTokens.danger, width: 1.5),
              ),
              child: Row(
                children: [
                  const Icon(Icons.warning_amber_rounded, color: AppTokens.danger, size: 24),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'CẢNH BÁO QUÉT THỪA (+$totalExcess SẢN PHẨM)',
                          style: const TextStyle(
                            fontSize: 13.5,
                            fontWeight: FontWeight.w900,
                            color: AppTokens.danger,
                          ),
                        ),
                        const SizedBox(height: 2),
                        Text(
                          'Đã quét $totalPicked/$totalReq thẻ · Vui lòng bỏ bớt thẻ thừa hoặc quét lại!',
                          style: const TextStyle(
                            fontSize: 12.5,
                            fontWeight: FontWeight.w700,
                            color: AppTokens.textMain,
                          ),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ],
          const SizedBox(height: 8),
          Expanded(
            child: Container(
              clipBehavior: Clip.antiAlias,
              decoration: _cardDecoration(),
              child: Column(
                children: [
                  Container(
                    height: 40,
                    padding: const EdgeInsets.symmetric(horizontal: 12),
                    decoration: const BoxDecoration(
                      color: AppTokens.surfaceHeader,
                      border: Border(bottom: BorderSide(color: AppTokens.border, width: 1.2)),
                    ),
                    child: Row(
                      children: [
                        Expanded(
                          child: Text(
                            isVerify ? 'Danh sách hàng cần xuất' : 'Hàng xuất tự do',
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(
                              fontSize: 14,
                              fontWeight: FontWeight.w800,
                              color: AppTokens.textMain,
                            ),
                          ),
                        ),
                        const SizedBox(width: 8),
                        Text(
                          isVerify
                              ? (totalReq > 0
                                  ? 'Đã quét: ${_outboundScannedEpcs.length}/$totalReq'
                                  : 'Đã quét: ${_outboundScannedEpcs.length}')
                              : 'Đã quét: ${_outboundScannedEpcs.length} thẻ',
                          style: TextStyle(
                            fontSize: 13,
                            fontWeight: FontWeight.w800,
                            color: totalExcess > 0
                                ? AppTokens.danger
                                : (isVerify && totalReq > 0 && totalPicked == totalReq
                                    ? AppTokens.success
                                    : AppTokens.primary),
                          ),
                        ),
                        if (_outboundScannedEpcs.isNotEmpty) ...[
                          const SizedBox(width: 10),
                          InkWell(
                            onTap: _resetOutboundScan,
                            child: const Padding(
                              padding: EdgeInsets.symmetric(horizontal: 4, vertical: 4),
                              child: Text(
                                'Quét lại',
                                style: TextStyle(
                                  fontSize: 13,
                                  color: AppTokens.danger,
                                  fontWeight: FontWeight.w800,
                                ),
                              ),
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                  Expanded(
                    child: isVerify
                        ? (gdnItems.isEmpty
                            ? _buildEmptyScanPrompt('Phiếu xuất chưa có danh mục sản phẩm')
                            : ListView(
                                children: [
                                  ...List.generate(gdnItems.length, (idx) {
                                    final line = gdnItems[idx];
                                    final name = line['item_name']?.toString() ??
                                        line['name']?.toString() ??
                                        line['sku']?.toString() ??
                                        'Sản phẩm';
                                    final req = int.tryParse(line['quantity']?.toString() ?? '0') ?? 0;
                                    final picked = int.tryParse(line['picked_quantity']?.toString() ?? '0') ?? 0;
                                    final isExcess = req > 0 && picked > req;
                                    final isExact = req > 0 && picked == req;
                                    final excessQty = isExcess ? (picked - req) : 0;
                                    return Container(
                                      decoration: BoxDecoration(
                                        color: isExcess
                                            ? AppTokens.dangerLight.withValues(alpha: 0.45)
                                            : (isExact
                                                ? AppTokens.successLight.withValues(alpha: 0.25)
                                                : Colors.transparent),
                                        border: const Border(
                                          bottom: BorderSide(color: AppTokens.border, width: 1),
                                        ),
                                      ),
                                      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                                      child: Row(
                                        children: [
                                          Expanded(
                                            child: Column(
                                              crossAxisAlignment: CrossAxisAlignment.start,
                                              children: [
                                                Text(
                                                  name,
                                                  maxLines: 1,
                                                  overflow: TextOverflow.ellipsis,
                                                  style: const TextStyle(
                                                    fontSize: 14.5,
                                                    fontWeight: FontWeight.w800,
                                                    color: AppTokens.textMain,
                                                  ),
                                                ),
                                                const SizedBox(height: 2),
                                                Text(
                                                  isExcess
                                                      ? '⚠ Quét thừa $excessQty sản phẩm (Vượt SL phiếu)'
                                                      : (isExact
                                                          ? '✔ Đã quét đủ số lượng cần xuất'
                                                          : (picked > 0
                                                              ? 'Đang quét · Còn thiếu ${req - picked} sản phẩm'
                                                              : 'Cần xuất: $req sản phẩm')),
                                                  maxLines: 1,
                                                  overflow: TextOverflow.ellipsis,
                                                  style: TextStyle(
                                                    fontSize: 12.5,
                                                    fontWeight: isExcess || isExact ? FontWeight.w800 : FontWeight.w600,
                                                    color: isExcess
                                                        ? AppTokens.danger
                                                        : (isExact
                                                            ? AppTokens.success
                                                            : (picked > 0 ? AppTokens.primaryDark : AppTokens.textHint)),
                                                  ),
                                                ),
                                              ],
                                            ),
                                          ),
                                          const SizedBox(width: 8),
                                          Container(
                                            padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                                            decoration: BoxDecoration(
                                              color: isExcess
                                                  ? AppTokens.dangerLight
                                                  : (isExact ? AppTokens.successLight : AppTokens.primaryLight),
                                              borderRadius: BorderRadius.circular(99),
                                              border: Border.all(
                                                color: isExcess
                                                    ? AppTokens.danger
                                                    : (isExact ? AppTokens.successBorder : AppTokens.primary),
                                                width: isExcess ? 1.4 : 1.0,
                                              ),
                                            ),
                                            child: Text(
                                              isExcess
                                                  ? '⚠ $picked / $req (+$excessQty)'
                                                  : (isExact ? '✔ $picked / $req' : '$picked / $req'),
                                              style: TextStyle(
                                                fontSize: 13,
                                                fontFamily: 'monospace',
                                                fontWeight: FontWeight.w900,
                                                color: isExcess
                                                    ? AppTokens.danger
                                                    : (isExact ? AppTokens.success : AppTokens.primaryDark),
                                              ),
                                            ),
                                          ),
                                        ],
                                      ),
                                    );
                                  }),
                                  if (_outboundScannedList.isNotEmpty) ...[
                                    Container(
                                      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 7),
                                      color: AppTokens.surfaceHeader,
                                      child: Text(
                                        'Thẻ RFID đã quét (${_outboundScannedList.length})',
                                        style: const TextStyle(
                                          fontSize: 12.5,
                                          fontWeight: FontWeight.w800,
                                          color: AppTokens.textSecondary,
                                        ),
                                      ),
                                    ),
                                    ...List.generate(_outboundScannedList.length, (idx) {
                                      final tag = _outboundScannedList[idx];
                                      final epc = tag['epc']?.toString() ?? '';
                                      final st = tag['status']?.toString() ?? 'MATCH';
                                      final isExcessTag = st == 'EXCESS';
                                      final tagName = tag['name']?.toString() ?? '';
                                      return Container(
                                        decoration: BoxDecoration(
                                          color: isExcessTag
                                              ? AppTokens.dangerLight.withValues(alpha: 0.3)
                                              : Colors.transparent,
                                          border: const Border(
                                            top: BorderSide(color: AppTokens.border, width: 1),
                                          ),
                                        ),
                                        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                                        child: Row(
                                          children: [
                                            Container(
                                              padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 3),
                                              decoration: BoxDecoration(
                                                color: isExcessTag ? AppTokens.dangerLight : AppTokens.successLight,
                                                borderRadius: BorderRadius.circular(6),
                                                border: Border.all(
                                                  color: isExcessTag ? AppTokens.danger : AppTokens.successBorder,
                                                ),
                                              ),
                                              child: Text(
                                                isExcessTag ? 'QUÉT THỪA' : 'KHỚP',
                                                style: TextStyle(
                                                  fontSize: 11.5,
                                                  fontWeight: FontWeight.w900,
                                                  color: isExcessTag ? AppTokens.danger : AppTokens.success,
                                                ),
                                              ),
                                            ),
                                            const SizedBox(width: 8),
                                            Expanded(
                                              child: Column(
                                                crossAxisAlignment: CrossAxisAlignment.start,
                                                children: [
                                                  Text(
                                                    _formatEpc(epc),
                                                    maxLines: 1,
                                                    overflow: TextOverflow.ellipsis,
                                                    style: const TextStyle(
                                                      fontSize: 13.5,
                                                      fontFamily: 'monospace',
                                                      fontWeight: FontWeight.w800,
                                                      color: AppTokens.textMain,
                                                    ),
                                                  ),
                                                  if (tagName.isNotEmpty)
                                                    Text(
                                                      tagName,
                                                      maxLines: 1,
                                                      overflow: TextOverflow.ellipsis,
                                                      style: const TextStyle(
                                                        fontSize: 12,
                                                        fontWeight: FontWeight.w600,
                                                        color: AppTokens.textHint,
                                                      ),
                                                    ),
                                                ],
                                              ),
                                            ),
                                            if (((tag['is_bulk'] as int?) ?? 0) == 1)
                                              InkWell(
                                                onTap: () {
                                                  final cur = (tag['quantity'] as int?) ?? 1;
                                                  final avail = (tag['avail_qty'] as int?) ?? cur;
                                                  _showEditTagQtyDialog('SL xuất (${_formatEpc(epc)})', cur, avail, (newQty) {
                                                    setState(() {
                                                      tag['quantity'] = newQty;
                                                      _recalculateOutboundMatches();
                                                    });
                                                  });
                                                },
                                                child: Container(
                                                  margin: const EdgeInsets.only(left: 6),
                                                  padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 3),
                                                  decoration: BoxDecoration(
                                                    color: AppTokens.primaryLight,
                                                    borderRadius: BorderRadius.circular(6),
                                                    border: Border.all(color: AppTokens.primary),
                                                  ),
                                                  child: Text(
                                                    'SL: ${(tag['quantity'] as int?) ?? 1}/${(tag['avail_qty'] as int?) ?? 1}',
                                                    style: const TextStyle(
                                                      fontSize: 11.5,
                                                      fontWeight: FontWeight.w800,
                                                      color: AppTokens.primary,
                                                    ),
                                                  ),
                                                ),
                                              ),
                                            InkWell(
                                              onTap: () {
                                                setState(() {
                                                  _outboundScannedEpcs.remove(epc);
                                                  _outboundScannedList.removeAt(idx);
                                                  _recalculateOutboundMatches();
                                                });
                                              },
                                              child: const Padding(
                                                padding: EdgeInsets.only(left: 8, top: 4, bottom: 4),
                                                child: Icon(Icons.close_rounded, size: 20, color: AppTokens.textSecondary),
                                              ),
                                            ),
                                          ],
                                        ),
                                      );
                                    }),
                                  ],
                                ],
                              ))
                        : (_outboundScannedList.isEmpty
                            ? _buildEmptyScanPrompt('Bóp cò quét thẻ RFID để xuất hàng tự do')
                            : ListView(
                                children: [
                                  ...List.generate(freeGroupList.length, (idx) {
                                    final grp = freeGroupList[idx];
                                    final name = grp['name']?.toString() ?? 'Sản phẩm';
                                    final sku = grp['sku']?.toString() ?? '';
                                    final count = grp['picked'] as int? ?? 0;
                                    return Container(
                                      decoration: const BoxDecoration(
                                        border: Border(
                                          bottom: BorderSide(color: AppTokens.border, width: 1),
                                        ),
                                      ),
                                      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                                      child: Row(
                                        children: [
                                          Expanded(
                                            child: Column(
                                              crossAxisAlignment: CrossAxisAlignment.start,
                                              children: [
                                                Text(
                                                  name,
                                                  maxLines: 1,
                                                  overflow: TextOverflow.ellipsis,
                                                  style: const TextStyle(
                                                    fontSize: 14.5,
                                                    fontWeight: FontWeight.w800,
                                                    color: AppTokens.textMain,
                                                  ),
                                                ),
                                                if (sku.isNotEmpty) ...[
                                                  const SizedBox(height: 2),
                                                  Text(
                                                    'SKU: $sku',
                                                    style: const TextStyle(
                                                      fontSize: 12.5,
                                                      fontWeight: FontWeight.w600,
                                                      color: AppTokens.textHint,
                                                    ),
                                                  ),
                                                ],
                                              ],
                                            ),
                                          ),
                                          const SizedBox(width: 8),
                                          Container(
                                            padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                                            decoration: BoxDecoration(
                                              color: AppTokens.successLight,
                                              borderRadius: BorderRadius.circular(99),
                                              border: Border.all(color: AppTokens.successBorder, width: 1.0),
                                            ),
                                            child: Text(
                                              'Đã nhặt: $count',
                                              style: const TextStyle(
                                                fontSize: 13,
                                                fontFamily: 'monospace',
                                                fontWeight: FontWeight.w900,
                                                color: AppTokens.success,
                                              ),
                                            ),
                                          ),
                                        ],
                                      ),
                                    );
                                  }),
                                  Container(
                                    padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 7),
                                    color: AppTokens.surfaceHeader,
                                    child: Text(
                                      'Thẻ RFID đã quét (${_outboundScannedList.length})',
                                      style: const TextStyle(
                                        fontSize: 12.5,
                                        fontWeight: FontWeight.w800,
                                        color: AppTokens.textSecondary,
                                      ),
                                    ),
                                  ),
                                  ...List.generate(_outboundScannedList.length, (idx) {
                                    final tag = _outboundScannedList[idx];
                                    final epc = tag['epc']?.toString() ?? '';
                                    final tagName = tag['name']?.toString() ?? '';
                                    return Container(
                                      decoration: const BoxDecoration(
                                        border: Border(
                                          top: BorderSide(color: AppTokens.border, width: 1),
                                        ),
                                      ),
                                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                                      child: Row(
                                        children: [
                                          Container(
                                            padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 3),
                                            decoration: BoxDecoration(
                                              color: AppTokens.successLight,
                                              borderRadius: BorderRadius.circular(6),
                                              border: Border.all(color: AppTokens.successBorder),
                                            ),
                                            child: const Text(
                                              'XUẤT',
                                              style: TextStyle(
                                                fontSize: 11.5,
                                                fontWeight: FontWeight.w900,
                                                color: AppTokens.success,
                                              ),
                                            ),
                                          ),
                                          const SizedBox(width: 8),
                                          Expanded(
                                            child: Column(
                                              crossAxisAlignment: CrossAxisAlignment.start,
                                              children: [
                                                Text(
                                                  _formatEpc(epc),
                                                  maxLines: 1,
                                                  overflow: TextOverflow.ellipsis,
                                                  style: const TextStyle(
                                                    fontSize: 13.5,
                                                    fontFamily: 'monospace',
                                                    fontWeight: FontWeight.w800,
                                                    color: AppTokens.textMain,
                                                  ),
                                                ),
                                                if (tagName.isNotEmpty)
                                                  Text(
                                                    tagName,
                                                    maxLines: 1,
                                                    overflow: TextOverflow.ellipsis,
                                                    style: const TextStyle(
                                                      fontSize: 12,
                                                      fontWeight: FontWeight.w600,
                                                      color: AppTokens.textHint,
                                                    ),
                                                  ),
                                              ],
                                            ),
                                          ),
                                          InkWell(
                                            onTap: () {
                                              setState(() {
                                                _outboundScannedEpcs.remove(epc);
                                                _outboundScannedList.removeAt(idx);
                                                _recalculateOutboundMatches();
                                              });
                                            },
                                            child: const Padding(
                                              padding: EdgeInsets.only(left: 8, top: 4, bottom: 4),
                                              child: Icon(Icons.close_rounded, size: 20, color: AppTokens.textSecondary),
                                            ),
                                          ),
                                        ],
                                      ),
                                    );
                                  }),
                                ],
                              )),
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 8),
          SizedBox(
            height: 48,
            child: ElevatedButton(
              style: totalExcess > 0
                  ? ElevatedButton.styleFrom(
                      backgroundColor: AppTokens.danger,
                      foregroundColor: Colors.white,
                      elevation: 0,
                      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                    )
                  : _primaryButtonStyle(),
              onPressed: _outboundScannedEpcs.isEmpty ? null : _submitOutboundGdn,
              child: Text(
                totalExcess > 0
                    ? '⚠ Quét thừa +$totalExcess thẻ · Kiểm tra lại'
                    : 'Xác nhận xuất (${_outboundScannedEpcs.length})',
                style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w800),
              ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildStocktakeView() {
    final expectedStock = _computeExpectedStockForStocktake();
    final missingCount = (expectedStock - _stocktakeMatchedCount) > 0
        ? (expectedStock - _stocktakeMatchedCount)
        : 0;
    return Padding(
      padding: const EdgeInsets.all(10),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Container(
            padding: const EdgeInsets.all(10),
            decoration: _cardDecoration(),
            child: Column(
              children: [
                Row(
                  children: [
                    const SizedBox(
                      width: 72,
                      child: Text(
                        'Ô kiểm kê',
                        style: TextStyle(
                          fontSize: 13.5,
                          fontWeight: FontWeight.w700,
                          color: AppTokens.textSecondary,
                        ),
                      ),
                    ),
                    Expanded(
                      child: Container(
                        height: 42,
                        padding: const EdgeInsets.symmetric(horizontal: 10),
                        decoration: _fieldBoxDecoration(),
                        child: DropdownButtonHideUnderline(
                          child: DropdownButton<String>(
                            isExpanded: true,
                            icon: const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppTokens.textMain),
                            value: _binsList.contains(_selectedBin) ? _selectedBin : '',
                            items: [
                              const DropdownMenuItem<String>(
                                value: '',
                                child: Text(
                                  'Tất cả / Không chọn ô kệ',
                                  style: TextStyle(
                                    fontSize: 14,
                                    fontWeight: FontWeight.w600,
                                    color: AppTokens.textHint,
                                  ),
                                ),
                              ),
                              ..._binsList.map((b) => DropdownMenuItem<String>(
                                    value: b,
                                    child: Text(
                                      b,
                                      style: const TextStyle(
                                        fontSize: 14.5,
                                        fontWeight: FontWeight.w800,
                                        color: AppTokens.textMain,
                                      ),
                                    ),
                                  )),
                            ],
                            onChanged: (v) {
                              _selectedBin = v ?? '';
                              _refilterStocktakeBySelection();
                            },
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    const SizedBox(
                      width: 72,
                      child: Text(
                        'Sản phẩm',
                        style: TextStyle(
                          fontSize: 13.5,
                          fontWeight: FontWeight.w700,
                          color: AppTokens.textSecondary,
                        ),
                      ),
                    ),
                    Expanded(
                      child: Container(
                        height: 42,
                        padding: const EdgeInsets.symmetric(horizontal: 10),
                        decoration: _fieldBoxDecoration(),
                        child: DropdownButtonHideUnderline(
                          child: DropdownButton<String>(
                            isExpanded: true,
                            icon: const Icon(Icons.keyboard_arrow_down_rounded, size: 22, color: AppTokens.textMain),
                            value: _itemsList.any((it) => it['sku']?.toString() == _stocktakeSelectedSku)
                                ? _stocktakeSelectedSku
                                : '',
                            items: [
                              const DropdownMenuItem<String>(
                                value: '',
                                child: Text(
                                  'Tất cả sản phẩm (Không lọc)',
                                  style: TextStyle(
                                    fontSize: 14,
                                    fontWeight: FontWeight.w600,
                                    color: AppTokens.textHint,
                                  ),
                                ),
                              ),
                              ..._itemsList.map((it) {
                                final sku = it['sku']?.toString() ?? '';
                                final name = it['name']?.toString() ?? '';
                                return DropdownMenuItem<String>(
                                  value: sku,
                                  child: Text(
                                    '$sku · $name',
                                    maxLines: 1,
                                    overflow: TextOverflow.ellipsis,
                                    style: const TextStyle(
                                      fontSize: 14,
                                      fontWeight: FontWeight.w700,
                                      color: AppTokens.textMain,
                                    ),
                                  ),
                                );
                              }),
                            ],
                            onChanged: (v) {
                              _stocktakeSelectedSku = v ?? '';
                              _triggerChannel.invokeMethod('clearTagCache');
                              _refilterStocktakeBySelection();
                            },
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    _buildCounterCell(
                      'Khớp ($expectedStock)',
                      _stocktakeMatchedCount,
                      AppTokens.success,
                      AppTokens.successLight,
                      AppTokens.successBorder,
                    ),
                    const SizedBox(width: 6),
                    _buildCounterCell(
                      'Thiếu',
                      missingCount,
                      missingCount > 0 ? AppTokens.danger : AppTokens.textSecondary,
                      missingCount > 0 ? AppTokens.dangerLight : AppTokens.surfaceHeader,
                      missingCount > 0 ? AppTokens.dangerBorder : AppTokens.border,
                    ),
                    const SizedBox(width: 6),
                    _buildCounterCell(
                      _stocktakeSelectedSku.isEmpty ? 'Chưa ĐK' : 'Lệch kệ',
                      _stocktakeSelectedSku.isEmpty ? _stocktakeUnknownCount : _stocktakeMisplacedCount,
                      AppTokens.warning,
                      AppTokens.warningLight,
                      AppTokens.warningBorder,
                    ),
                  ],
                ),
              ],
            ),
          ),
          const SizedBox(height: 8),
          Expanded(
            child: Container(
              clipBehavior: Clip.antiAlias,
              decoration: _cardDecoration(),
              child: _stocktakeScannedList.isEmpty
                  ? _buildEmptyScanPrompt('Giữ cò súng để kiểm kê thẻ RFID trong ô kệ')
                  : Builder(
                      builder: (ctx) {
                        final groupMap = <String, Map<String, dynamic>>{};
                        final orderedGroups = <Map<String, dynamic>>[];
                        for (final entry in _stocktakeScannedList) {
                          final sku = (entry['sku']?.toString() ?? '').trim();
                          final rawName = (entry['name']?.toString() ?? '').trim();
                          final st = entry['status']?.toString() ?? 'UNKNOWN';
                          final isUnknown = st == 'UNKNOWN' || (sku.isEmpty && rawName.isEmpty);
                          final key = isUnknown ? '__UNKNOWN__' : (sku.isNotEmpty ? sku : rawName);
                          var grp = groupMap[key];
                          if (grp == null) {
                            grp = {
                              'sku': isUnknown ? '' : sku,
                              'name': isUnknown ? 'Thẻ chưa đăng ký' : (rawName.isNotEmpty ? rawName : sku),
                              'is_unknown': isUnknown,
                              'count': 0,
                              'match': 0,
                              'misplaced': 0,
                              'unknown': 0,
                            };
                            groupMap[key] = grp;
                            orderedGroups.add(grp);
                          }
                          grp['count'] = (grp['count'] as int) + 1;
                          if (st == 'MATCH') {
                            grp['match'] = (grp['match'] as int) + 1;
                          } else if (st == 'MISPLACED') {
                            grp['misplaced'] = (grp['misplaced'] as int) + 1;
                          } else {
                            grp['unknown'] = (grp['unknown'] as int) + 1;
                          }
                        }

                        return ListView.separated(
                          itemCount: orderedGroups.length,
                          separatorBuilder: (_, _) => const Divider(height: 1, thickness: 1, color: AppTokens.border),
                          itemBuilder: (ctx, idx) {
                            final grp = orderedGroups[idx];
                            final sku = grp['sku']?.toString() ?? '';
                            final name = grp['name']?.toString() ?? '';
                            final isUnknown = grp['is_unknown'] == true;
                            final count = grp['count'] as int;
                            final misplaced = grp['misplaced'] as int;
                            final fg = isUnknown
                                ? AppTokens.danger
                                : (misplaced > 0 ? AppTokens.warning : AppTokens.success);
                            final bg = isUnknown
                                ? AppTokens.dangerLight
                                : (misplaced > 0 ? AppTokens.warningLight : AppTokens.successLight);
                            final statusLabel = isUnknown
                                ? 'Chưa ĐK'
                                : (misplaced > 0 ? 'Lệch kệ ($misplaced)' : '');
                            final subLine = sku.isNotEmpty
                                ? (statusLabel.isNotEmpty ? 'SKU: $sku · $statusLabel' : 'SKU: $sku')
                                : statusLabel;

                            return Padding(
                              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 9),
                              child: Row(
                                children: [
                                  Expanded(
                                    child: Column(
                                      crossAxisAlignment: CrossAxisAlignment.start,
                                      children: [
                                        Text(
                                          name,
                                          maxLines: 2,
                                          overflow: TextOverflow.ellipsis,
                                          style: const TextStyle(
                                            fontSize: 14,
                                            fontWeight: FontWeight.w800,
                                            color: AppTokens.textMain,
                                          ),
                                        ),
                                        if (subLine.isNotEmpty) ...[
                                          const SizedBox(height: 2),
                                          Text(
                                            subLine,
                                            maxLines: 1,
                                            overflow: TextOverflow.ellipsis,
                                            style: TextStyle(
                                              fontSize: 12,
                                              fontWeight: FontWeight.w700,
                                              color: isUnknown || misplaced > 0 ? fg : AppTokens.textHint,
                                            ),
                                          ),
                                        ],
                                      ],
                                    ),
                                  ),
                                  const SizedBox(width: 8),
                                  Container(
                                    padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
                                    decoration: BoxDecoration(
                                      color: bg,
                                      borderRadius: BorderRadius.circular(6),
                                      border: Border.all(color: fg.withValues(alpha: 0.4)),
                                    ),
                                    child: Text(
                                      '$count sản phẩm',
                                      style: TextStyle(fontSize: 12.5, fontWeight: FontWeight.w900, color: fg),
                                    ),
                                  ),
                                ],
                              ),
                            );
                          },
                        );
                      },
                    ),
            ),
          ),
          const SizedBox(height: 8),
          Row(
            children: [
              Expanded(
                child: SizedBox(
                  height: 48,
                  child: ElevatedButton(
                    style: _primaryButtonStyle(),
                    onPressed: _stocktakeScannedList.isEmpty ? null : _submitStocktake,
                    child: Text(
                      'Lưu phiếu kiểm kê (${_stocktakeScannedList.length})',
                      style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w800),
                    ),
                  ),
                ),
              ),
              const SizedBox(width: 8),
              SizedBox(
                width: 96,
                height: 48,
                child: OutlinedButton(
                  style: OutlinedButton.styleFrom(
                    backgroundColor: AppTokens.surface,
                    padding: const EdgeInsets.symmetric(horizontal: 8),
                    side: const BorderSide(color: AppTokens.inputBorder, width: 1.5),
                    shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                  ),
                  onPressed: _resetStocktake,
                  child: const Text(
                    'Làm mới',
                    style: TextStyle(
                      fontSize: 13.5,
                      fontWeight: FontWeight.w800,
                      color: AppTokens.textMain,
                    ),
                  ),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }

  Widget _buildCounterCell(String label, int value, Color fg, Color bg, Color borderColor) {
    return Expanded(
      child: Container(
        padding: const EdgeInsets.symmetric(vertical: 7),
        decoration: BoxDecoration(
          color: bg,
          borderRadius: BorderRadius.circular(8),
          border: Border.all(color: borderColor, width: 1.2),
        ),
        child: Column(
          children: [
            Text(
              '$value',
              style: TextStyle(
                fontSize: 18,
                fontWeight: FontWeight.w900,
                color: fg,
                fontFamily: 'monospace',
              ),
            ),
            Text(
              label,
              style: TextStyle(
                fontSize: 12,
                fontWeight: FontWeight.w800,
                color: fg,
              ),
            ),
          ],
        ),
      ),
    );
  }

  String _foldVietnamese(String input) {
    if (input.isEmpty) return '';
    const src = 'àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ';
    const dst = 'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd';
    final lower = input.toLowerCase();
    final buffer = StringBuffer();
    for (int i = 0; i < lower.length; i++) {
      final ch = lower[i];
      final idx = src.indexOf(ch);
      buffer.write(idx >= 0 ? dst[idx] : ch);
    }
    return buffer.toString();
  }

  bool _matchesSearchTokens(List<String> tokens, String haystack) {
    if (tokens.isEmpty) return true;
    final folded = _foldVietnamese(haystack);
    for (final t in tokens) {
      if (!folded.contains(t)) return false;
    }
    return true;
  }

  List<Map<String, dynamic>> _computeSearchGroups({bool ignoreQuery = false}) {
    final foldedQuery = ignoreQuery ? '' : _foldVietnamese(_searchQuery.trim());
    final tokens = foldedQuery.split(RegExp(r'\s+')).where((t) => t.isNotEmpty).toList();
    final Map<String, Map<String, dynamic>> groups = {};

    for (final item in _itemsList) {
      final sku = (item['sku']?.toString() ?? '').trim();
      final name = (item['name']?.toString() ?? '').trim();
      if (sku.isEmpty && name.isEmpty) continue;
      final key = sku.isNotEmpty ? sku.toUpperCase() : name.toUpperCase();
      groups[key] = {
        'key': key,
        'sku': sku,
        'name': name.isNotEmpty ? name : sku,
        'bins': <String, int>{},
        'epcs': <Map<String, dynamic>>[],
        'matchedByAsset': false,
      };
    }

    for (final entry in _knownAssetsByEpc.entries) {
      final epc = entry.key;
      final asset = entry.value;
      final sku = (asset['sku']?.toString() ?? '').trim();
      final name = (asset['name']?.toString() ?? '').trim();
      final binCode = (asset['bin_code']?.toString() ?? '').trim();
      final binLabel = binCode.isEmpty ? 'Chưa gán ô' : binCode;
      final key = sku.isNotEmpty ? sku.toUpperCase() : (name.isNotEmpty ? name.toUpperCase() : epc);

      final matchesAsset = tokens.isEmpty ||
          _matchesSearchTokens(tokens, '$epc $sku $name $binCode');

      if (!matchesAsset) continue;

      final group = groups.putIfAbsent(key, () => {
            'key': key,
            'sku': sku,
            'name': name.isNotEmpty ? name : (sku.isNotEmpty ? sku : epc),
            'bins': <String, int>{},
            'epcs': <Map<String, dynamic>>[],
            'matchedByAsset': true,
          });
      group['matchedByAsset'] = true;
      final binsMap = group['bins'] as Map<String, int>;
      binsMap[binLabel] = (binsMap[binLabel] ?? 0) + 1;
      (group['epcs'] as List<Map<String, dynamic>>).add({
        'epc': epc,
        'bin': binLabel,
        'name': name,
      });
    }

    final result = <Map<String, dynamic>>[];
    for (final g in groups.values) {
      final sku = g['sku']?.toString() ?? '';
      final name = g['name']?.toString() ?? '';
      final epcs = g['epcs'] as List<Map<String, dynamic>>;
      final matchedByMeta = tokens.isEmpty || _matchesSearchTokens(tokens, '$sku $name');
      if (tokens.isEmpty) {
        if (epcs.isNotEmpty || _itemsList.length <= 50 || ignoreQuery) {
          result.add(g);
        }
      } else if (epcs.isNotEmpty || matchedByMeta) {
        result.add(g);
      }
    }

    result.sort((a, b) {
      final countA = (a['epcs'] as List).length;
      final countB = (b['epcs'] as List).length;
      if (countA != countB) return countB.compareTo(countA);
      return (a['sku']?.toString() ?? '').compareTo(b['sku']?.toString() ?? '');
    });

    return result;
  }

  Widget _buildSearchView() {
    if (_selectedSearchKey.isNotEmpty) {
      final allGroups = _computeSearchGroups(ignoreQuery: true);
      Map<String, dynamic>? selectedGroup;
      for (final g in allGroups) {
        if (g['key']?.toString() == _selectedSearchKey) {
          selectedGroup = g;
          break;
        }
      }
      if (selectedGroup != null) {
        return _buildSearchDetailView(selectedGroup);
      }
    }

    final groups = _computeSearchGroups();
    int totalMatchedTags = 0;
    for (final g in groups) {
      totalMatchedTags += (g['epcs'] as List).length;
    }

    return Padding(
      padding: const EdgeInsets.all(10),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Container(
            padding: const EdgeInsets.all(10),
            decoration: _cardDecoration(),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                TextField(
                  controller: _searchController,
                  onChanged: (v) => setState(() => _searchQuery = v),
                  style: const TextStyle(
                    fontSize: 14.5,
                    fontWeight: FontWeight.w700,
                    color: AppTokens.textMain,
                  ),
                  decoration: InputDecoration(
                    hintText: 'Tìm tên SP, SKU, ô kệ hoặc quét RFID...',
                    prefixIcon: const Icon(Icons.search_rounded, color: AppTokens.primary, size: 22),
                    suffixIcon: _searchQuery.isNotEmpty
                        ? IconButton(
                            icon: const Icon(Icons.clear_rounded, color: AppTokens.textHint, size: 20),
                            onPressed: () {
                              _searchController.clear();
                              setState(() {
                                _searchQuery = '';
                                _searchLastScannedEpc = '';
                              });
                            },
                          )
                        : null,
                    isDense: true,
                    contentPadding: const EdgeInsets.symmetric(horizontal: 10, vertical: 10),
                  ),
                ),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  runSpacing: 4,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    Container(
                      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                      decoration: BoxDecoration(
                        color: AppTokens.primaryLight,
                        borderRadius: BorderRadius.circular(6),
                      ),
                      child: Text(
                        '${groups.length} mặt hàng · $totalMatchedTags sản phẩm tồn kho',
                        style: const TextStyle(
                          fontSize: 12,
                          fontWeight: FontWeight.w800,
                          color: AppTokens.primaryDark,
                        ),
                      ),
                    ),
                    if (_searchLastScannedEpc.isNotEmpty)
                      Container(
                        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                        decoration: BoxDecoration(
                          color: AppTokens.successLight,
                          borderRadius: BorderRadius.circular(6),
                          border: Border.all(color: AppTokens.successBorder),
                        ),
                        child: Text(
                          'Vừa quét: ${_formatEpc(_searchLastScannedEpc)}',
                          style: const TextStyle(
                            fontSize: 11.5,
                            fontFamily: 'monospace',
                            fontWeight: FontWeight.w800,
                            color: AppTokens.success,
                          ),
                        ),
                      ),
                  ],
                ),
              ],
            ),
          ),
          const SizedBox(height: 8),
          Expanded(
            child: Container(
              clipBehavior: Clip.antiAlias,
              decoration: _cardDecoration(),
              child: groups.isEmpty
                  ? _buildEmptyScanPrompt(
                      _searchQuery.isEmpty
                          ? 'Nhập từ khóa hoặc bóp cò để quét thẻ tra cứu'
                          : 'Không tìm thấy sản phẩm hoặc thẻ RFID phù hợp',
                    )
                  : ListView.separated(
                      padding: const EdgeInsets.all(8),
                      itemCount: groups.length,
                      separatorBuilder: (_, _) => const SizedBox(height: 8),
                      itemBuilder: (ctx, idx) {
                        final g = groups[idx];
                        final key = g['key']?.toString() ?? '';
                        final sku = g['sku']?.toString() ?? '';
                        final name = g['name']?.toString() ?? '';
                        final binsMap = g['bins'] as Map<String, int>;
                        final epcs = g['epcs'] as List<Map<String, dynamic>>;

                        return Material(
                          color: AppTokens.surfaceHeader,
                          borderRadius: BorderRadius.circular(8),
                          child: InkWell(
                            borderRadius: BorderRadius.circular(8),
                            onTap: () {
                              setState(() {
                                _selectedSearchKey = key;
                                _searchTargetEpc = '';
                                _searchMatchedEpcs.clear();
                                _searchMatchedList.clear();
                              });
                              _syncContinuousScanMode();
                            },
                            child: Container(
                              padding: const EdgeInsets.all(10),
                              decoration: BoxDecoration(
                                borderRadius: BorderRadius.circular(8),
                                border: Border.all(color: AppTokens.border, width: 1.1),
                              ),
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.stretch,
                                children: [
                                  Row(
                                    crossAxisAlignment: CrossAxisAlignment.center,
                                    children: [
                                      Expanded(
                                        child: Column(
                                          crossAxisAlignment: CrossAxisAlignment.start,
                                          children: [
                                            Text(
                                              name,
                                              maxLines: 2,
                                              overflow: TextOverflow.ellipsis,
                                              style: const TextStyle(
                                                fontSize: 14,
                                                fontWeight: FontWeight.w800,
                                                color: AppTokens.textMain,
                                              ),
                                            ),
                                            if (sku.isNotEmpty) ...[
                                              const SizedBox(height: 2),
                                              Text(
                                                'SKU: $sku',
                                                style: const TextStyle(
                                                  fontSize: 12,
                                                  fontFamily: 'monospace',
                                                  fontWeight: FontWeight.w700,
                                                  color: AppTokens.textHint,
                                                ),
                                              ),
                                            ],
                                          ],
                                        ),
                                      ),
                                      const SizedBox(width: 8),
                                      Container(
                                        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                                        decoration: BoxDecoration(
                                          color: epcs.isNotEmpty ? AppTokens.successLight : AppTokens.disabledBg,
                                          borderRadius: BorderRadius.circular(6),
                                          border: Border.all(
                                            color: epcs.isNotEmpty ? AppTokens.successBorder : AppTokens.border,
                                          ),
                                        ),
                                        child: Text(
                                          '${epcs.length} sản phẩm',
                                          style: TextStyle(
                                            fontSize: 12.5,
                                            fontWeight: FontWeight.w900,
                                            color: epcs.isNotEmpty ? AppTokens.success : AppTokens.textSecondary,
                                          ),
                                        ),
                                      ),
                                      const SizedBox(width: 4),
                                      const Icon(
                                        Icons.chevron_right_rounded,
                                        color: AppTokens.textHint,
                                        size: 20,
                                      ),
                                    ],
                                  ),
                                  if (binsMap.isNotEmpty) ...[
                                    const SizedBox(height: 6),
                                    Wrap(
                                      spacing: 6,
                                      runSpacing: 4,
                                      children: binsMap.entries.map((be) {
                                        return Container(
                                          padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 2),
                                          decoration: BoxDecoration(
                                            color: AppTokens.surface,
                                            borderRadius: BorderRadius.circular(5),
                                            border: Border.all(color: AppTokens.inputBorder),
                                          ),
                                          child: Text(
                                            '${be.key}: ${be.value}',
                                            style: const TextStyle(
                                              fontSize: 11.5,
                                              fontWeight: FontWeight.w800,
                                              color: AppTokens.textSecondary,
                                            ),
                                          ),
                                        );
                                      }).toList(),
                                    ),
                                  ],
                                ],
                              ),
                            ),
                          ),
                        );
                      },
                    ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildSearchDetailView(Map<String, dynamic> group) {
    final sku = group['sku']?.toString() ?? '';
    final name = group['name']?.toString() ?? '';
    final binsMap = group['bins'] as Map<String, int>;
    final epcs = group['epcs'] as List<Map<String, dynamic>>;
    final binsSummary = binsMap.isEmpty
        ? 'Chưa có vị trí lưu kho (0 thẻ)'
        : binsMap.entries.map((e) => '${e.key} (${e.value} thẻ)').join(', ');

    return Padding(
      padding: const EdgeInsets.all(10),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              OutlinedButton.icon(
                style: OutlinedButton.styleFrom(
                  backgroundColor: AppTokens.surface,
                  foregroundColor: AppTokens.textMain,
                  side: const BorderSide(color: AppTokens.inputBorder),
                  padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                  shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                ),
                onPressed: () {
                  if (_isTriggerActive) _onTriggerUp();
                  _stopGeigerBeep();
                  setState(() {
                    _selectedSearchKey = '';
                    _searchTargetEpc = '';
                    _searchMatchedEpcs.clear();
                    _searchMatchedList.clear();
                  });
                  _syncContinuousScanMode();
                },
                icon: const Icon(Icons.arrow_back_rounded, size: 18),
                label: const Text(
                  'Quay lại danh sách',
                  style: TextStyle(fontSize: 13, fontWeight: FontWeight.w800),
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Expanded(
            child: ListView(
              children: [
                Container(
                  padding: const EdgeInsets.all(12),
                  decoration: _cardDecoration(),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        name,
                        style: const TextStyle(
                          fontSize: 15.5,
                          fontWeight: FontWeight.w900,
                          color: AppTokens.textMain,
                        ),
                      ),
                      if (sku.isNotEmpty) ...[
                        const SizedBox(height: 4),
                        Text(
                          'SKU: $sku',
                          style: const TextStyle(
                            fontSize: 12.5,
                            fontFamily: 'monospace',
                            fontWeight: FontWeight.w800,
                            color: AppTokens.textHint,
                          ),
                        ),
                      ],
                    ],
                  ),
                ),
                const SizedBox(height: 8),
                IntrinsicHeight(
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Expanded(
                        child: Container(
                          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 14),
                          decoration: BoxDecoration(
                            color: epcs.isNotEmpty ? AppTokens.successLight : AppTokens.disabledBg,
                            borderRadius: BorderRadius.circular(10),
                            border: Border.all(
                              color: epcs.isNotEmpty ? AppTokens.successBorder : AppTokens.border,
                              width: 1.5,
                            ),
                          ),
                          child: Column(
                            mainAxisAlignment: MainAxisAlignment.center,
                            children: [
                              Text(
                                'TỒN KHO',
                                style: TextStyle(
                                  fontSize: 12,
                                  fontWeight: FontWeight.w900,
                                  color: epcs.isNotEmpty ? AppTokens.success : AppTokens.textSecondary,
                                ),
                              ),
                              const SizedBox(height: 6),
                              Text(
                                '${epcs.length}',
                                style: TextStyle(
                                  fontSize: 28,
                                  fontWeight: FontWeight.w900,
                                  color: epcs.isNotEmpty ? AppTokens.success : AppTokens.textSecondary,
                                ),
                              ),
                              const SizedBox(height: 2),
                              Text(
                                'sản phẩm',
                                style: TextStyle(
                                  fontSize: 12,
                                  fontWeight: FontWeight.w700,
                                  color: epcs.isNotEmpty ? AppTokens.success : AppTokens.textHint,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Container(
                          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 14),
                          decoration: BoxDecoration(
                            color: binsMap.isEmpty ? AppTokens.surfaceHeader : AppTokens.primaryLight,
                            borderRadius: BorderRadius.circular(10),
                            border: Border.all(
                              color: binsMap.isEmpty ? AppTokens.border : AppTokens.primary,
                              width: 1.5,
                            ),
                          ),
                          child: Column(
                            mainAxisAlignment: MainAxisAlignment.center,
                            children: [
                              Text(
                                'VỊ TRÍ',
                                style: TextStyle(
                                  fontSize: 12,
                                  fontWeight: FontWeight.w900,
                                  color: binsMap.isEmpty ? AppTokens.textSecondary : AppTokens.primaryDark,
                                ),
                              ),
                              const SizedBox(height: 6),
                              if (binsMap.isEmpty)
                                const Text(
                                  'Chưa có',
                                  textAlign: TextAlign.center,
                                  style: TextStyle(
                                    fontSize: 18,
                                    fontWeight: FontWeight.w900,
                                    color: AppTokens.textHint,
                                  ),
                                )
                              else if (binsMap.length == 1)
                                Text(
                                  binsMap.keys.first,
                                  textAlign: TextAlign.center,
                                  style: TextStyle(
                                    fontSize: 22,
                                    fontWeight: FontWeight.w900,
                                    color: binsMap.keys.first == 'Chưa gán ô'
                                        ? AppTokens.warning
                                        : AppTokens.primaryDark,
                                  ),
                                )
                              else
                                Wrap(
                                  alignment: WrapAlignment.center,
                                  spacing: 6,
                                  runSpacing: 6,
                                  children: binsMap.entries.map((be) {
                                    final isUnassigned = be.key == 'Chưa gán ô';
                                    return Container(
                                      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                                      decoration: BoxDecoration(
                                        color: AppTokens.surface,
                                        borderRadius: BorderRadius.circular(6),
                                        border: Border.all(
                                          color: isUnassigned ? AppTokens.warningBorder : AppTokens.primary,
                                        ),
                                      ),
                                      child: Text(
                                        '${be.key}: ${be.value}',
                                        style: TextStyle(
                                          fontSize: 13.5,
                                          fontWeight: FontWeight.w900,
                                          color: isUnassigned ? AppTokens.warning : AppTokens.primaryDark,
                                        ),
                                      ),
                                    );
                                  }).toList(),
                                ),
                            ],
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 8),
                Container(
                  padding: const EdgeInsets.all(12),
                  decoration: BoxDecoration(
                    color: _searchMatchedEpcs.isNotEmpty
                        ? AppTokens.successLight
                        : (_isTriggerActive ? AppTokens.warningLight : AppTokens.surface),
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(
                      color: _searchMatchedEpcs.isNotEmpty
                          ? AppTokens.successBorder
                          : (_isTriggerActive ? AppTokens.warningBorder : AppTokens.border),
                      width: 1.4,
                    ),
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Row(
                        children: [
                          Icon(
                            _searchMatchedEpcs.isNotEmpty ? Icons.check_circle_rounded : Icons.radar_rounded,
                            color: _searchMatchedEpcs.isNotEmpty
                                ? AppTokens.success
                                : (_isTriggerActive ? AppTokens.warning : AppTokens.primary),
                            size: 26,
                          ),
                          const SizedBox(width: 8),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  _searchMatchedEpcs.isNotEmpty
                                      ? 'ĐÃ TÌM THẤY!'
                                      : (_isTriggerActive
                                          ? 'Đang dò tìm: $name'
                                          : 'Bóp cò PDA để dò tìm sản phẩm'),
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: TextStyle(
                                    fontSize: 13.5,
                                    fontWeight: FontWeight.w900,
                                    color: _searchMatchedEpcs.isNotEmpty
                                        ? AppTokens.success
                                        : (_isTriggerActive ? AppTokens.warning : AppTokens.primaryDark),
                                  ),
                                ),
                                const SizedBox(height: 2),
                                Text(
                                  'Vị trí cất: $binsSummary',
                                  style: const TextStyle(
                                    fontSize: 12,
                                    fontWeight: FontWeight.w800,
                                    color: AppTokens.textMain,
                                  ),
                                ),
                              ],
                            ),
                          ),
                          if (_searchMatchedEpcs.isNotEmpty) ...[
                            const SizedBox(width: 6),
                            SizedBox(
                              height: 32,
                              child: OutlinedButton(
                                style: OutlinedButton.styleFrom(
                                  backgroundColor: AppTokens.surface,
                                  foregroundColor: AppTokens.textSecondary,
                                  side: const BorderSide(color: AppTokens.border),
                                  padding: const EdgeInsets.symmetric(horizontal: 10),
                                  shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                                ),
                                onPressed: () {
                                  _stopGeigerBeep();
                                  setState(() {
                                    _searchMatchedEpcs.clear();
                                    _searchMatchedList.clear();
                                  });
                                },
                                child: const Text('Xóa', style: TextStyle(fontSize: 12, fontWeight: FontWeight.w800)),
                              ),
                            ),
                          ],
                        ],
                      ),
                      const SizedBox(height: 10),
                      Row(
                        mainAxisAlignment: MainAxisAlignment.spaceBetween,
                        children: [
                          Text(
                            _geigerSignalPercent > 0
                                ? 'Tín hiệu gần: $_geigerSignalPercent%'
                                : (_isTriggerActive
                                    ? 'Chưa bắt được tín hiệu thẻ'
                                    : 'Giữ cò súng RFID và rà quanh kệ'),
                            style: TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w800,
                              color: _geigerSignalPercent >= 70
                                  ? AppTokens.success
                                  : (_geigerSignalPercent > 0
                                      ? AppTokens.primaryDark
                                      : AppTokens.textSecondary),
                            ),
                          ),
                          if (_geigerLastRssi != 0)
                            Text(
                              '$_geigerLastRssi dBm',
                              style: const TextStyle(
                                fontSize: 11.5,
                                fontFamily: 'monospace',
                                fontWeight: FontWeight.w800,
                                color: AppTokens.textSecondary,
                              ),
                            ),
                        ],
                      ),
                      const SizedBox(height: 5),
                      ClipRRect(
                        borderRadius: BorderRadius.circular(6),
                        child: LinearProgressIndicator(
                          value: _geigerSignalPercent / 100.0,
                          minHeight: 10,
                          backgroundColor: AppTokens.border,
                          valueColor: AlwaysStoppedAnimation<Color>(
                            _geigerSignalPercent >= 70
                                ? AppTokens.success
                                : (_geigerSignalPercent >= 35
                                    ? AppTokens.warning
                                    : AppTokens.primary),
                          ),
                        ),
                      ),
                      if (_searchMatchedList.isNotEmpty) ...[
                        const SizedBox(height: 8),
                        const Text(
                          'Thẻ khớp vừa quét được:',
                          style: TextStyle(
                            fontSize: 12,
                            fontWeight: FontWeight.w800,
                            color: AppTokens.success,
                          ),
                        ),
                        const SizedBox(height: 4),
                        ..._searchMatchedList.take(10).map((hit) {
                          final hitEpc = hit['epc']?.toString() ?? '';
                          final hitBin = hit['bin']?.toString() ?? '';
                          return Padding(
                            padding: const EdgeInsets.only(top: 4),
                            child: Container(
                              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 5),
                              decoration: BoxDecoration(
                                color: AppTokens.surface,
                                borderRadius: BorderRadius.circular(6),
                                border: Border.all(color: AppTokens.successBorder),
                              ),
                              child: Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      _formatEpc(hitEpc),
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                      style: const TextStyle(
                                        fontSize: 12,
                                        fontFamily: 'monospace',
                                        fontWeight: FontWeight.w800,
                                        color: AppTokens.textMain,
                                      ),
                                    ),
                                  ),
                                  const SizedBox(width: 6),
                                  Text(
                                    hitBin,
                                    style: const TextStyle(
                                      fontSize: 11.5,
                                      fontWeight: FontWeight.w800,
                                      color: AppTokens.success,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                          );
                        }),
                      ],
                    ],
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Future<void> _syncLicenseNow() async {
    if (_syncingLicense) return;
    final deviceId = (widget.licenseInfo?['deviceId']?.toString() ?? '').trim();
    if (deviceId.isEmpty) {
      _showToast('Không xác định được mã máy PDA.');
      return;
    }
    final licKey = (widget.licenseInfo?['licenseKey']?.toString() ?? widget.licenseInfo?['licenseId']?.toString() ?? '').trim();
    setState(() => _syncingLicense = true);
    try {
      final raw = licKey.isNotEmpty
          ? await OnlineLicenseClient.verify(licenseKey: licKey, machineId: deviceId)
          : await OnlineLicenseClient.activateByMachine(machineId: deviceId);
      final parsed = OnlineLicenseClient.parseResult(
        raw,
        machineId: deviceId,
        fallbackLicenseKey: licKey,
      );
      if (parsed['ok'] == true) {
        final saved = await _triggerChannel.invokeMethod('saveOnlineLicense', parsed['payload']);
        if (saved is Map && (saved['code'] as int? ?? -1) == 0) {
          final updated = Map<String, dynamic>.from(saved);
          widget.onLicenseUpdated?.call(updated);
          _showToast('Đã đồng bộ License (HSD: ${updated['expireDate'] ?? '-'})');
          return;
        }
      }
      final msg = (parsed['message'] ?? '').toString().trim();
      _showToast(msg.isNotEmpty ? msg : 'Không thể đồng bộ license từ nhatminh.tech');
    } catch (e) {
      _showToast('Lỗi đồng bộ license: $e');
    } finally {
      if (mounted) setState(() => _syncingLicense = false);
    }
  }

  Widget _buildSettingsView() {
    return ListView(
      padding: const EdgeInsets.all(10),
      children: [
        Container(
          padding: const EdgeInsets.all(12),
          decoration: _cardDecoration(),
          child: Row(
            children: [
              Container(
                width: 44,
                height: 44,
                decoration: BoxDecoration(
                  color: AppTokens.primaryLight,
                  borderRadius: BorderRadius.circular(8),
                ),
                child: const Icon(Icons.badge_rounded, color: AppTokens.primaryDark, size: 24),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      _accountFullName,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(
                        fontSize: 14.5,
                        fontWeight: FontWeight.w800,
                        color: AppTokens.textMain,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Wrap(
                      crossAxisAlignment: WrapCrossAlignment.center,
                      spacing: 6,
                      runSpacing: 2,
                      children: [
                        Text(
                          '@$_accountUsername',
                          style: const TextStyle(
                            fontSize: 12.5,
                            fontWeight: FontWeight.w600,
                            color: AppTokens.textHint,
                          ),
                        ),
                        Container(
                          padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 1.5),
                          decoration: BoxDecoration(
                            color: _accountRole == 'ADMIN' ? AppTokens.warningLight : AppTokens.primaryLight,
                            borderRadius: BorderRadius.circular(4),
                          ),
                          child: Text(
                            _accountRole == 'ADMIN' ? 'QUẢN TRỊ' : 'NHÂN VIÊN',
                            style: TextStyle(
                              fontSize: 10.5,
                              fontWeight: FontWeight.w800,
                              color: _accountRole == 'ADMIN' ? AppTokens.warning : AppTokens.primaryDark,
                            ),
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
              SizedBox(
                height: 38,
                child: ElevatedButton.icon(
                  style: ElevatedButton.styleFrom(
                    backgroundColor: AppTokens.dangerLight,
                    foregroundColor: AppTokens.danger,
                    elevation: 0,
                    side: const BorderSide(color: AppTokens.dangerBorder, width: 1.2),
                    shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                    padding: const EdgeInsets.symmetric(horizontal: 10),
                  ),
                  onPressed: _showLogoutConfirmDialog,
                  icon: const Icon(Icons.logout_rounded, size: 16),
                  label: const Text(
                    'Đăng xuất',
                    style: TextStyle(fontSize: 12.5, fontWeight: FontWeight.w800),
                  ),
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 10),
        Container(
          padding: const EdgeInsets.all(14),
          decoration: _cardDecoration(),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  const Expanded(
                    child: Text(
                      'Công suất phát RFID (UHF Power)',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 14.5,
                        fontWeight: FontWeight.w800,
                        color: AppTokens.textMain,
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Container(
                    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                    decoration: BoxDecoration(
                      color: AppTokens.primaryLight,
                      borderRadius: BorderRadius.circular(6),
                    ),
                    child: Text(
                      '$_rfPowerDbm dBm',
                      style: const TextStyle(
                        fontSize: 14.5,
                        fontFamily: 'monospace',
                        fontWeight: FontWeight.w900,
                        color: AppTokens.primaryDark,
                      ),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 6),
              SliderTheme(
                data: SliderThemeData(
                  trackHeight: 6,
                  activeTrackColor: AppTokens.primary,
                  inactiveTrackColor: AppTokens.border,
                  thumbColor: AppTokens.primaryDark,
                  overlayColor: AppTokens.primary.withValues(alpha: 0.15),
                ),
                child: Slider(
                  value: _rfPowerDbm.toDouble().clamp(5, 33),
                  min: 5,
                  max: 33,
                  divisions: 28,
                  onChanged: (val) => setState(() => _rfPowerDbm = val.round()),
                  onChangeEnd: (val) => _applyPowerDbm(val.round(), showFeedback: true),
                ),
              ),
              const Divider(height: 18, thickness: 1.2, color: AppTokens.border),
              Row(
                children: [
                  const Expanded(
                    child: Text(
                      'Âm báo quét thẻ (Tít tít)',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        fontSize: 14.5,
                        fontWeight: FontWeight.w800,
                        color: AppTokens.textMain,
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  SizedBox(
                    height: 40,
                    child: OutlinedButton(
                      style: OutlinedButton.styleFrom(
                        backgroundColor: _soundEnabled ? AppTokens.success : AppTokens.surfaceHeader,
                        foregroundColor: _soundEnabled ? Colors.white : AppTokens.textMain,
                        side: BorderSide(
                          color: _soundEnabled ? AppTokens.success : AppTokens.inputBorder,
                          width: 1.5,
                        ),
                        padding: const EdgeInsets.symmetric(horizontal: 16),
                        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                      ),
                      onPressed: () => _toggleSound(!_soundEnabled),
                      child: Text(
                        _soundEnabled ? 'ĐANG BẬT' : 'ĐANG TẮT',
                        style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w800),
                      ),
                    ),
                  ),
                ],
              ),
            ],
          ),
        ),
        const SizedBox(height: 10),
        Container(
          padding: const EdgeInsets.all(14),
          decoration: _cardDecoration(),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const Text(
                'Địa chỉ IP Máy chủ WMS (PC)',
                style: TextStyle(
                  fontSize: 14.5,
                  fontWeight: FontWeight.w800,
                  color: AppTokens.textMain,
                ),
              ),
              const SizedBox(height: 12),
              Row(
                children: [
                  Expanded(
                    flex: 7,
                    child: TextField(
                      controller: _ipHostController,
                      keyboardType: TextInputType.url,
                      style: const TextStyle(
                        fontSize: 15,
                        fontFamily: 'monospace',
                        fontWeight: FontWeight.w800,
                        color: AppTokens.textMain,
                      ),
                      decoration: const InputDecoration(
                        labelText: 'Địa chỉ IP',
                        isDense: true,
                        contentPadding: EdgeInsets.symmetric(horizontal: 12, vertical: 12),
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    flex: 3,
                    child: TextField(
                      controller: _ipPortController,
                      keyboardType: TextInputType.number,
                      style: const TextStyle(
                        fontSize: 15,
                        fontFamily: 'monospace',
                        fontWeight: FontWeight.w800,
                        color: AppTokens.textMain,
                      ),
                      decoration: const InputDecoration(
                        labelText: 'Cổng',
                        hintText: '3000',
                        isDense: true,
                        contentPadding: EdgeInsets.symmetric(horizontal: 12, vertical: 12),
                      ),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 12),
              SizedBox(
                height: 46,
                child: ElevatedButton(
                  style: _primaryButtonStyle(),
                  onPressed: _saveSettingsAndConnect,
                  child: const Text(
                    'LƯU ĐỊA CHỈ IP & KẾT NỐI MÁY CHỦ',
                    style: TextStyle(fontSize: 13.5, fontWeight: FontWeight.w800),
                  ),
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 12),
        Container(
          padding: const EdgeInsets.all(14),
          decoration: _cardDecoration(),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const Text(
                'Bản quyền thiết bị (License PDA)',
                style: TextStyle(
                  fontSize: 14.5,
                  fontWeight: FontWeight.w800,
                  color: AppTokens.textMain,
                ),
              ),
              const SizedBox(height: 8),
              Text(
                'Mã máy PDA: ${widget.licenseInfo?['deviceId'] ?? '-'}',
                style: const TextStyle(fontSize: 13, fontFamily: 'monospace', fontWeight: FontWeight.w800, color: AppTokens.primaryDark),
              ),
              const SizedBox(height: 4),
              Text(
                'Khách hàng: ${widget.licenseInfo?['customer'] ?? '-'} · Mã: ${widget.licenseInfo?['licenseId'] ?? '-'}',
                style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w600, color: AppTokens.textSecondary),
              ),
              const SizedBox(height: 4),
              Text(
                'Hạn dùng: ${widget.licenseInfo?['expireDate'] ?? '-'}',
                style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w700, color: AppTokens.success),
              ),
              const SizedBox(height: 10),
              SizedBox(
                height: 42,
                child: ElevatedButton.icon(
                  style: ElevatedButton.styleFrom(
                    backgroundColor: AppTokens.primary,
                    foregroundColor: Colors.white,
                    elevation: 0,
                    shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                  ),
                  onPressed: _syncingLicense ? null : _syncLicenseNow,
                  icon: const Icon(Icons.sync_rounded, size: 18),
                  label: Text(
                    _syncingLicense ? 'ĐANG ĐỒNG BỘ...' : 'ĐỒNG BỘ LICENSE ONLINE',
                    style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w800),
                  ),
                ),
              ),
              const SizedBox(height: 8),
              SizedBox(
                height: 42,
                child: OutlinedButton.icon(
                  style: OutlinedButton.styleFrom(
                    foregroundColor: AppTokens.primaryDark,
                    side: const BorderSide(color: AppTokens.primary, width: 1.4),
                    shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                  ),
                  onPressed: () {
                    final deviceId = widget.licenseInfo?['deviceId']?.toString() ?? '';
                    Navigator.of(context).push(
                      MaterialPageRoute(
                        builder: (_) => LicenseActivationScreen(
                          initialServerUrl: _serverUrl,
                          licenseStatus: widget.licenseInfo ?? {'code': -1, 'deviceId': deviceId},
                          onActivated: (lic, newUrl) {
                            widget.onLicenseUpdated?.call(lic);
                            Navigator.of(context).pop();
                            _showToast('Đã cập nhật License PDA thành công');
                          },
                        ),
                      ),
                    );
                  },
                  icon: const Icon(Icons.verified_user_rounded, size: 18),
                  label: const Text('CẬP NHẬT / GIA HẠN LICENSE', style: TextStyle(fontSize: 13, fontWeight: FontWeight.w800)),
                ),
              ),
            ],
          ),
        ),
      ],
    );
  }
}
