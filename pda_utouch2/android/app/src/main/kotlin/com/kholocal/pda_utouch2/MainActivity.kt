package com.kholocal.pda_utouch2

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.SoundPool
import android.media.ToneGenerator
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.util.Base64
import android.view.KeyEvent
import androidx.core.content.FileProvider
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.lang.reflect.Method
import java.lang.reflect.Proxy
import java.math.BigInteger
import java.net.HttpURLConnection
import java.net.URL
import java.security.KeyFactory
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.Signature
import java.security.spec.RSAPublicKeySpec
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone
import javax.crypto.Cipher
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel
import kotlin.concurrent.thread

class MainActivity : FlutterActivity() {
    private val channelName = "com.kholocal.pda/trigger"
    private val prefsName = "wms_utouch2_prefs"
    private var methodChannel: MethodChannel? = null
    private var utouchDriver: UtouchRfidDriver? = null
    private val uiHandler = Handler(Looper.getMainLooper())
    private val tagBatchLock = Any()
    private val pendingTagBatch = LinkedHashMap<String, Int>()
    private var tagBatchScheduled = false
    private val flushTagBatchRunnable = Runnable {
        val batch: List<Map<String, Any>>
        synchronized(tagBatchLock) {
            tagBatchScheduled = false
            if (pendingTagBatch.isEmpty()) return@Runnable
            batch = pendingTagBatch.entries.map { mapOf("epc" to it.key, "rssi" to it.value) }
            pendingTagBatch.clear()
        }
        if (triggerHeld && !barcodeTriggerMode) {
            methodChannel?.invokeMethod("onTagsBatch", batch)
        }
    }
    private var mBarcodeScanner: Any? = null
    private var mBarcodeStartScanMethod: Method? = null
    private var mBarcodeStopScanMethod: Method? = null
    private var mBarcodeOpenMethod: Method? = null
    private var mBarcodeCloseMethod: Method? = null
    private var mBarcodeEnableMethod: Method? = null
    private var mBarcodeDisableMethod: Method? = null
    private var mBarcodeAidlService: Any? = null
    private var mServiceEnableMethod: Method? = null
    private var mServiceDisableMethod: Method? = null
    private var soundPool: SoundPool? = null
    private var scanSoundId: Int = 0
    @Volatile
    private var scanSoundReady: Boolean = false
    private var toneGenerator: ToneGenerator? = null

    @Volatile
    private var soundEnabled: Boolean = true
    @Volatile
    private var triggerHeld: Boolean = false
    @Volatile
    private var barcodeTriggerMode: Boolean = false

    private val triggerKeys = setOf(
        KeyEvent.KEYCODE_BUTTON_R1,
        KeyEvent.KEYCODE_BUTTON_L1,
        KeyEvent.KEYCODE_BUTTON_R2,
        KeyEvent.KEYCODE_BUTTON_L2,
        KeyEvent.KEYCODE_BUTTON_THUMBL,
        KeyEvent.KEYCODE_BUTTON_THUMBR,
        KeyEvent.KEYCODE_F1,
        KeyEvent.KEYCODE_F2,
        KeyEvent.KEYCODE_F3,
        KeyEvent.KEYCODE_F4,
        KeyEvent.KEYCODE_F5,
        KeyEvent.KEYCODE_F6,
        KeyEvent.KEYCODE_F7,
        KeyEvent.KEYCODE_F8,
        KeyEvent.KEYCODE_F9,
        KeyEvent.KEYCODE_F10,
        KeyEvent.KEYCODE_F11,
        KeyEvent.KEYCODE_F12,
        KeyEvent.KEYCODE_PROG_RED,
        KeyEvent.KEYCODE_PROG_GREEN,
        KeyEvent.KEYCODE_PROG_YELLOW,
        KeyEvent.KEYCODE_PROG_BLUE,
        KeyEvent.KEYCODE_STEM_1,
        KeyEvent.KEYCODE_STEM_2,
        KeyEvent.KEYCODE_STEM_3,
        131, 132, 133, 134, 135, 136, 137, 138, 139, 140, 141, 142,
        248, 249, 250, 252, 280,
        288, 289, 290, 291, 292, 293, 294, 295,
        301, 302, 303,
        500, 501, 502, 520, 521, 522, 523,
        600, 601
    )

    private fun isTriggerKeyEvent(event: KeyEvent): Boolean {
        val code = event.keyCode
        val scanCode = event.scanCode
        return triggerKeys.contains(code) ||
            scanCode == 248 ||
            scanCode == 249 ||
            scanCode == 250 ||
            scanCode == 252 ||
            scanCode == 280 ||
            scanCode == 293 ||
            scanCode == 301 ||
            scanCode == 520 ||
            scanCode == 521
    }

    private fun initBarcodeAidlService() {
        try {
            if (mBarcodeAidlService != null) return
            val smClass = Class.forName("android.os.ServiceManager")
            val getService = smClass.getMethod("getService", String::class.java)
            val binder = getService.invoke(null, "barcodescanner") ?: return
            val stubClass = Class.forName("com.seuic.scanservice.IScanAidlInterface\$Stub")
            val asInterface = stubClass.getMethod("asInterface", Class.forName("android.os.IBinder"))
            val service = asInterface.invoke(null, binder) ?: return
            mBarcodeAidlService = service
            mServiceEnableMethod = try { service.javaClass.getMethod("enable") } catch (_: Throwable) { null }
            mServiceDisableMethod = try { service.javaClass.getMethod("disable") } catch (_: Throwable) { null }
        } catch (_: Throwable) {}
    }

    private fun initBarcodeScanner() {
        try {
            if (mBarcodeScanner != null) return
            val scannerClass = Class.forName("com.seuic.scanner.ScannerFactory")
            val getScanner = scannerClass.getMethod("getScanner", Context::class.java)
            mBarcodeScanner = getScanner.invoke(null, applicationContext) ?: getScanner.invoke(null, this)
            mBarcodeScanner?.let { scanner ->
                val clazz = scanner.javaClass
                mBarcodeOpenMethod = try { clazz.getMethod("open") } catch (_: Throwable) { null }
                mBarcodeCloseMethod = try { clazz.getMethod("close") } catch (_: Throwable) { null }
                mBarcodeEnableMethod = try { clazz.getMethod("enable") } catch (_: Throwable) { null }
                mBarcodeDisableMethod = try { clazz.getMethod("disable") } catch (_: Throwable) { null }
                mBarcodeStartScanMethod = try { clazz.getMethod("startScan") } catch (_: Throwable) {
                    try { clazz.getMethod("scan") } catch (_: Throwable) { null }
                }
                mBarcodeStopScanMethod = try { clazz.getMethod("stopScan") } catch (_: Throwable) { null }
                registerBarcodeCallback(scanner)
            }
        } catch (_: Throwable) {}
    }

    private fun registerBarcodeCallback(scanner: Any) {
        try {
            val callbackClass = Class.forName("com.seuic.scanner.DecodeInfoCallBack")
            val proxy = Proxy.newProxyInstance(
                callbackClass.classLoader,
                arrayOf(callbackClass)
            ) { _, method, args ->
                if (method.name == "onDecodeComplete" && args != null && args.isNotEmpty()) {
                    val decodeInfo = args[0]
                    if (decodeInfo != null) {
                        var barcodeStr: String? = null
                        try {
                            val field = decodeInfo.javaClass.getField("barcode")
                            barcodeStr = field.get(decodeInfo) as? String
                        } catch (_: Throwable) {}
                        if (barcodeStr.isNullOrEmpty()) {
                            try {
                                val field = decodeInfo.javaClass.getField("data")
                                barcodeStr = field.get(decodeInfo) as? String
                            } catch (_: Throwable) {}
                        }
                        if (barcodeStr.isNullOrEmpty()) {
                            try {
                                val m = decodeInfo.javaClass.getMethod("getBarcode")
                                barcodeStr = m.invoke(decodeInfo) as? String
                            } catch (_: Throwable) {}
                        }
                        if (!barcodeStr.isNullOrEmpty() && barcodeTriggerMode) {
                            val clean = barcodeStr.trim()
                            runOnUiThread {
                                playScanBeep()
                                methodChannel?.invokeMethod("onBarcodeScanned", mapOf("barcode" to clean))
                            }
                        }
                    }
                }
                null
            }
            val setCallbackMethod = scanner.javaClass.getMethod("setDecodeInfoCallBack", callbackClass)
            setCallbackMethod.invoke(scanner, proxy)
        } catch (_: Throwable) {}
    }

    private fun startBarcodeScan() {
        try {
            if (mBarcodeScanner == null) initBarcodeScanner()
            mBarcodeStartScanMethod?.invoke(mBarcodeScanner)
        } catch (_: Throwable) {}
        try {
            sendBroadcast(Intent("com.android.server.scannerservice.broadcast").apply {
                putExtra("action", "ACTION_SCAN")
                putExtra("action_start", "START_SCAN")
                putExtra("scanner_enabled", true)
                putExtra("key_enabled", true)
            })
            sendBroadcast(Intent("com.android.server.scannerservice.broadcast").apply {
                putExtra("action", "SCANNER_START")
            })
            sendBroadcast(Intent("android.intent.action.SCAN_TRIGGER"))
            sendBroadcast(Intent("com.seuic.scanner.action.SCAN"))
            sendBroadcast(Intent("com.seuic.scanner.action.START_SCAN"))
        } catch (_: Throwable) {}
    }

    private fun stopBarcodeScan() {
        try {
            mBarcodeStopScanMethod?.invoke(mBarcodeScanner)
        } catch (_: Throwable) {}
        try {
            sendBroadcast(Intent("com.android.server.scannerservice.broadcast").apply {
                putExtra("action", "ACTION_STOP_SCAN")
            })
            sendBroadcast(Intent("com.seuic.scanner.action.STOP_SCAN"))
        } catch (_: Throwable) {}
    }

    private fun enableBarcodeHardware(enabled: Boolean) {
        initBarcodeAidlService()
        if (enabled) {
            try {
                if (mBarcodeScanner == null) initBarcodeScanner()
                mBarcodeOpenMethod?.invoke(mBarcodeScanner)
                mBarcodeEnableMethod?.invoke(mBarcodeScanner)
            } catch (_: Throwable) {}
            try {
                mServiceEnableMethod?.invoke(mBarcodeAidlService)
            } catch (_: Throwable) {}
            try {
                sendBroadcast(Intent("com.android.server.scannerservice.broadcast").apply {
                    putExtra("action", "SCANNER_START")
                    putExtra("scanner_enabled", true)
                    putExtra("key_enabled", true)
                })
                sendBroadcast(Intent("com.seuic.scanner.action.SCANNER_ENABLED").apply {
                    putExtra("enabled", true)
                })
                sendBroadcast(Intent("com.android.scanner.ENABLED").apply {
                    putExtra("enabled", true)
                })
            } catch (_: Throwable) {}
        } else {
            stopBarcodeScan()
            try {
                if (mBarcodeScanner == null) initBarcodeScanner()
                mBarcodeStopScanMethod?.invoke(mBarcodeScanner)
                mBarcodeDisableMethod?.invoke(mBarcodeScanner)
                mBarcodeCloseMethod?.invoke(mBarcodeScanner)
            } catch (_: Throwable) {}
            try {
                mServiceDisableMethod?.invoke(mBarcodeAidlService)
            } catch (_: Throwable) {}
            try {
                sendBroadcast(Intent("com.android.server.scannerservice.broadcast").apply {
                    putExtra("action", "SCANNER_STOP")
                    putExtra("action_stop", "STOP_SCAN")
                    putExtra("scanner_enabled", false)
                    putExtra("key_enabled", false)
                })
                sendBroadcast(Intent("com.seuic.scanner.action.STOP_SCAN"))
                sendBroadcast(Intent("com.seuic.scanner.action.SCANNER_ENABLED").apply {
                    putExtra("enabled", false)
                })
                sendBroadcast(Intent("com.android.scanner.ENABLED").apply {
                    putExtra("enabled", false)
                })
            } catch (_: Throwable) {}
        }
    }

    private fun setTriggerHeld(held: Boolean, source: String) {
        if (held) {
            if (!triggerHeld) {
                triggerHeld = true
                runOnUiThread {
                    methodChannel?.invokeMethod("onTriggerDown", mapOf("source" to source))
                }
            }
            if (barcodeTriggerMode) {
                thread {
                    startBarcodeScan()
                }
            } else {
                thread {
                    utouchDriver?.requestStartInventory()
                }
            }
        } else {
            triggerHeld = false
            runOnUiThread {
                methodChannel?.invokeMethod("onTriggerUp", mapOf("source" to source))
            }
            if (barcodeTriggerMode) {
                thread {
                    stopBarcodeScan()
                }
            } else {
                thread {
                    utouchDriver?.requestStopInventory()
                }
            }
        }
    }

    private fun ensureAudibleMusicStream() {
        try {
            val am = getSystemService(Context.AUDIO_SERVICE) as? AudioManager ?: return
            val current = am.getStreamVolume(AudioManager.STREAM_MUSIC)
            if (current == 0) {
                val max = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC)
                val target = ((max * 2) / 3).coerceAtLeast(1)
                am.setStreamVolume(AudioManager.STREAM_MUSIC, target, 0)
            }
        } catch (_: Throwable) {}
    }

    private fun initSound() {
        volumeControlStream = AudioManager.STREAM_MUSIC
        if (soundEnabled) {
            ensureAudibleMusicStream()
        }
        try {
            val attrs = AudioAttributes.Builder()
                .setUsage(AudioAttributes.USAGE_MEDIA)
                .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                .build()
            val sp = SoundPool.Builder()
                .setMaxStreams(6)
                .setAudioAttributes(attrs)
                .build()
            sp.setOnLoadCompleteListener { _, sampleId, status ->
                if (status == 0 && sampleId == scanSoundId) {
                    scanSoundReady = true
                }
            }
            scanSoundId = sp.load(this, R.raw.scan, 1)
            soundPool = sp
        } catch (_: Throwable) {}
        try {
            toneGenerator = ToneGenerator(AudioManager.STREAM_MUSIC, 100)
        } catch (_: Throwable) {}
    }

    private fun playScanBeep() {
        if (!soundEnabled) return
        try {
            val sp = soundPool
            if (sp != null && scanSoundId != 0 && scanSoundReady) {
                val streamId = sp.play(scanSoundId, 1f, 1f, 1, 0, 1f)
                if (streamId != 0) return
            }
        } catch (_: Throwable) {}
        try {
            toneGenerator?.startTone(ToneGenerator.TONE_PROP_BEEP, 45)
        } catch (_: Throwable) {}
    }

    private val triggerReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            val action = intent?.action ?: return
            when {
                action.contains("KEY_DOWN", ignoreCase = true) ||
                action.contains("BUTTON_DOWN", ignoreCase = true) ||
                action.contains("TRIGGER_DOWN", ignoreCase = true) -> {
                    setTriggerHeld(true, action)
                }
                action.contains("KEY_UP", ignoreCase = true) ||
                action.contains("BUTTON_UP", ignoreCase = true) ||
                action.contains("TRIGGER_UP", ignoreCase = true) -> {
                    setTriggerHeld(false, action)
                }
                action == "android.intent.action.FUN_KEY" ||
                action == "com.seuic.scanner.action.KEY_EVENT" -> {
                    val isDown = intent.getBooleanExtra("down", false) ||
                        intent.getBooleanExtra("key_down", false) ||
                        intent.getIntExtra("action", -1) == KeyEvent.ACTION_DOWN ||
                        intent.getIntExtra("state", -1) == 1
                    setTriggerHeld(isDown, action)
                }
                action == "com.scanner.broadcast" ||
                action == "com.android.scanner.broadcast" ||
                action == "com.android.server.scannerservice.broadcast" ||
                action == "com.seuic.scanner.action.SCANNER_RESULT" -> {
                    val code = intent.getStringExtra("scannerdata")
                        ?: intent.getStringExtra("barcode")
                        ?: intent.getStringExtra("data")
                        ?: intent.getStringExtra("epc")
                        ?: ""
                    if (code.isNotEmpty() && barcodeTriggerMode) {
                        methodChannel?.invokeMethod("onBarcodeScanned", mapOf("barcode" to code.trim()))
                    }
                }
                action == "com.rfid.EPC_TAG" ||
                action == "com.seuic.uhf.action.TAG_EPC" -> {
                    if (!triggerHeld || barcodeTriggerMode) return
                    val epc = intent.getStringExtra("epc")
                        ?: intent.getStringExtra("data")
                        ?: ""
                    if (epc.isNotEmpty()) {
                        methodChannel?.invokeMethod("onTagScanned", mapOf("epc" to epc.trim()))
                    }
                }
            }
        }
    }

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        val channel = MethodChannel(flutterEngine.dartExecutor.binaryMessenger, channelName)
        methodChannel = channel

        val prefs = getSharedPreferences(prefsName, Context.MODE_PRIVATE)
        val savedPower = prefs.getInt("rf_power", 30).coerceIn(5, 33)
        soundEnabled = prefs.getBoolean("sound_enabled", true)
        initSound()

        val driver = UtouchRfidDriver(this, savedPower) { epc, rssi ->
            if (!triggerHeld || barcodeTriggerMode) return@UtouchRfidDriver
            var shouldSchedule = false
            synchronized(tagBatchLock) {
                pendingTagBatch[epc] = rssi
                if (!tagBatchScheduled) {
                    tagBatchScheduled = true
                    shouldSchedule = true
                }
            }
            if (shouldSchedule) {
                uiHandler.postDelayed(flushTagBatchRunnable, 40L)
            }
        }
        utouchDriver = driver
        thread {
            driver.ensureReady()
            enableBarcodeHardware(false)
        }

        channel.setMethodCallHandler { call, result ->
            when (call.method) {
                "startInventory" -> {
                    triggerHeld = true
                    thread {
                        val started = driver.requestStartInventory()
                        runOnUiThread { result.success(started) }
                    }
                }
                "stopInventory" -> {
                    triggerHeld = false
                    uiHandler.removeCallbacks(flushTagBatchRunnable)
                    synchronized(tagBatchLock) {
                        pendingTagBatch.clear()
                        tagBatchScheduled = false
                    }
                    thread {
                        driver.requestStopInventory()
                        runOnUiThread { result.success(true) }
                    }
                }
                "clearTagCache" -> {
                    driver.clearTagCache()
                    result.success(true)
                }
                "setContinuousMode" -> {
                    val enabled = call.argument<Boolean>("enabled") ?: false
                    val targetEpcs = call.argument<List<String>>("targetEpcs")
                    driver.setContinuousMode(enabled, targetEpcs)
                    result.success(true)
                }
                "setBarcodeTriggerMode" -> {
                    val enabled = call.argument<Boolean>("enabled") ?: false
                    barcodeTriggerMode = enabled
                    if (enabled) {
                        thread { driver.requestStopInventory() }
                    }
                    thread { enableBarcodeHardware(enabled) }
                    result.success(true)
                }
                "playBeep" -> {
                    playScanBeep()
                    result.success(true)
                }
                "setSoundEnabled" -> {
                    val enabled = call.argument<Boolean>("enabled") ?: true
                    soundEnabled = enabled
                    prefs.edit().putBoolean("sound_enabled", enabled).apply()
                    if (enabled) {
                        ensureAudibleMusicStream()
                        playScanBeep()
                    }
                    result.success(mapOf("soundEnabled" to soundEnabled))
                }
                "getDeviceInfo" -> {
                    val savedUrl = prefs.getString("server_url", "") ?: ""
                    val power = driver.getPower()
                    val savedSession = prefs.getString("user_session", null)
                    result.success(
                        mapOf(
                            "manufacturer" to (Build.MANUFACTURER ?: ""),
                            "model" to (Build.MODEL ?: ""),
                            "sdkInt" to Build.VERSION.SDK_INT,
                            "osRelease" to (Build.VERSION.RELEASE ?: ""),
                            "serverUrl" to savedUrl,
                            "rfPower" to power,
                            "soundEnabled" to soundEnabled,
                            "uhfReady" to driver.isHardwareOpen(),
                            "temperature" to driver.getTemperature(),
                            "userSession" to savedSession,
                            "deviceLicenseId" to getPdaMachineId()
                        )
                    )
                }
                "getLicenseStatus" -> {
                    val rawOnline = prefs.getString("pda_online_license_json", "") ?: ""
                    val rawB64 = prefs.getString("pda_license_b64", "") ?: ""
                    val onlineJson = openPdaStore(rawOnline) ?: ""
                    val b64 = openPdaStore(rawB64) ?: rawB64
                    val onlineRes = if (onlineJson.isNotBlank()) verifyOnlineLicenseJson(onlineJson) else emptyMap()
                    val offlineRes = verifyPdaLicenseBase64(b64)
                    val resultMap = when {
                        (onlineRes["code"] as? Int) == 0 -> onlineRes
                        (offlineRes["code"] as? Int) == 0 -> offlineRes
                        onlineJson.isNotBlank() -> onlineRes
                        else -> offlineRes
                    }
                    result.success(resultMap)
                }
                "activateLicenseBase64" -> {
                    val b64 = (call.argument<String>("licenseB64") ?: "").trim()
                    val res = verifyPdaLicenseBase64(b64)
                    val code = (res["code"] as? Int) ?: -1
                    if (code == 0) {
                        val sealed = sealPdaStore(b64)
                        if (sealed != null) {
                            prefs.edit().putString("pda_license_b64", sealed).apply()
                        }
                    }
                    result.success(res)
                }
                "saveOnlineLicense" -> {
                    var licenseKey = (call.argument<String>("licenseKey") ?: "").trim().uppercase(Locale.US)
                    var customer = (call.argument<String>("customer") ?: "").trim()
                    var productCode = (call.argument<String>("productCode") ?: "").trim()
                    var expireDate = (call.argument<String>("expireDate") ?: "").trim()
                    val issuedAtUtc = (call.argument<String>("issuedAtUtc") ?: "").trim()
                    val offlineUntilUtc = (call.argument<String>("offlineUntilUtc") ?: "").trim()
                    val offlineGraceDays = (call.argument<Number>("offlineGraceDays")?.toInt()) ?: 7
                    val signature = (call.argument<String>("signature") ?: "").trim()
                    val certMachineId = (call.argument<String>("machineId") ?: "").trim().uppercase(Locale.US)
                    val certificateB64 = (call.argument<String>("certificateB64") ?: "").trim()
                    val machineId = if (certMachineId.isNotEmpty()) certMachineId else getPdaMachineId()
                    if (certificateB64.isNotEmpty()) {
                        val certRes = verifyPdaLicenseBase64(certificateB64)
                        if ((certRes["code"] as? Int) == 0) {
                            val sealedB64 = sealPdaStore(certificateB64)
                            if (sealedB64 != null) {
                                prefs.edit().putString("pda_license_b64", sealedB64).apply()
                            }
                            if (customer.isEmpty()) customer = (certRes["customer"] as? String ?: "").trim()
                            if (expireDate.isEmpty()) expireDate = (certRes["expireDate"] as? String ?: "").trim()
                            if (productCode.isEmpty()) productCode = (certRes["deviceType"] as? String ?: "").trim()
                            if (licenseKey.isEmpty()) licenseKey = (certRes["licenseId"] as? String ?: "").trim()
                        }
                    }
                    val obj = JSONObject()
                    obj.put("licenseKey", licenseKey)
                    obj.put("customer", customer)
                    obj.put("productCode", productCode)
                    obj.put("machineId", machineId)
                    obj.put("expireDate", expireDate)
                    obj.put("issuedAtUtc", issuedAtUtc)
                    obj.put("offlineUntilUtc", offlineUntilUtc)
                    obj.put("offlineGraceDays", offlineGraceDays)
                    obj.put("signature", signature)
                    val rawJson = obj.toString()
                    val res = verifyOnlineLicenseJson(rawJson)
                    if ((res["code"] as? Int) == 0) {
                        val sealedOnline = sealPdaStore(rawJson)
                        if (sealedOnline != null) {
                            prefs.edit().putString("pda_online_license_json", sealedOnline).apply()
                            writePdaShadowLastSeenUtc(System.currentTimeMillis())
                        }
                    }
                    result.success(res)
                }
                "clearLicense" -> {
                    prefs.edit()
                        .remove("pda_license_b64")
                        .remove("pda_online_license_json")
                        .apply()
                    result.success(true)
                }
                "getAppVersion" -> {
                    val ver = try {
                        packageManager.getPackageInfo(packageName, 0).versionName ?: "1.0.0"
                    } catch (_: Throwable) {
                        "1.0.0"
                    }
                    result.success(ver)
                }
                "downloadAndInstallApk" -> {
                    val apkUrl = (call.argument<String>("url") ?: "").trim()
                    if (!apkUrl.startsWith("https://")) {
                        result.success(mapOf("ok" to false, "error" to "URL không hợp lệ"))
                    } else {
                        thread {
                            try {
                                val apkFile = File(cacheDir, "wms_update.apk")
                                if (apkFile.exists()) apkFile.delete()
                                var currentUrl = apkUrl
                                var conn: HttpURLConnection? = null
                                for (hop in 0 until 5) {
                                    val c = (URL(currentUrl).openConnection() as HttpURLConnection).apply {
                                        connectTimeout = 15000
                                        readTimeout = 60000
                                        instanceFollowRedirects = false
                                        setRequestProperty("User-Agent", "WMS-EAM-PDA-Updater")
                                    }
                                    val code = c.responseCode
                                    if (code in 301..308) {
                                        val loc = c.getHeaderField("Location") ?: ""
                                        c.disconnect()
                                        if (!loc.startsWith("https://")) break
                                        currentUrl = loc
                                    } else {
                                        conn = c
                                        break
                                    }
                                }
                                if (conn == null || conn.responseCode != 200) {
                                    conn?.disconnect()
                                    uiHandler.post { result.success(mapOf("ok" to false, "error" to "Tải APK thất bại")) }
                                    return@thread
                                }
                                conn.inputStream.use { input ->
                                    FileOutputStream(apkFile).use { output ->
                                        input.copyTo(output, 16384)
                                    }
                                }
                                conn.disconnect()
                                val uri = FileProvider.getUriForFile(this, "$packageName.fileprovider", apkFile)
                                val intent = Intent(Intent.ACTION_VIEW).apply {
                                    setDataAndType(uri, "application/vnd.android.package-archive")
                                    addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                                    addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                                }
                                uiHandler.post {
                                    startActivity(intent)
                                    result.success(mapOf("ok" to true))
                                }
                            } catch (e: Throwable) {
                                uiHandler.post {
                                    result.success(mapOf("ok" to false, "error" to (e.message ?: "Lỗi cập nhật")))
                                }
                            }
                        }
                    }
                }
                "saveUserSession" -> {
                    val session = call.argument<String>("session")
                    if (session.isNullOrEmpty()) {
                        prefs.edit().remove("user_session").apply()
                    } else {
                        prefs.edit().putString("user_session", session).apply()
                    }
                    result.success(true)
                }
                "getUserSession" -> {
                    val saved = prefs.getString("user_session", null)
                    result.success(saved)
                }
                "clearUserSession" -> {
                    prefs.edit().remove("user_session").apply()
                    result.success(true)
                }
                "setPower" -> {
                    val powerArg = (call.argument<Number>("power")?.toInt() ?: 30).coerceIn(5, 33)
                    prefs.edit().putInt("rf_power", powerArg).apply()
                    thread {
                        val applied = driver.setPower(powerArg)
                        runOnUiThread {
                            result.success(
                                mapOf(
                                    "applied" to applied,
                                    "rfPower" to driver.getPower(),
                                    "uhfReady" to driver.isHardwareOpen()
                                )
                            )
                        }
                    }
                }
                "saveConfig" -> {
                    val urlArg = call.argument<String>("serverUrl")?.trim()
                    val powerArg = call.argument<Number>("rfPower")?.toInt()?.coerceIn(5, 33)
                    val soundArg = call.argument<Boolean>("soundEnabled")
                    val editor = prefs.edit()
                    if (!urlArg.isNullOrEmpty()) {
                        editor.putString("server_url", urlArg)
                    }
                    if (powerArg != null) {
                        editor.putInt("rf_power", powerArg)
                    }
                    if (soundArg != null) {
                        soundEnabled = soundArg
                        editor.putBoolean("sound_enabled", soundArg)
                    }
                    editor.apply()
                    thread {
                        val applied = if (powerArg != null) driver.setPower(powerArg) else true
                        runOnUiThread {
                            result.success(
                                mapOf(
                                    "applied" to applied,
                                    "rfPower" to driver.getPower(),
                                    "soundEnabled" to soundEnabled,
                                    "uhfReady" to driver.isHardwareOpen(),
                                    "temperature" to driver.getTemperature()
                                )
                            )
                        }
                    }
                }
                else -> result.notImplemented()
            }
        }
    }

    override fun onResume() {
        super.onResume()
        volumeControlStream = AudioManager.STREAM_MUSIC
        thread {
            utouchDriver?.ensureReady()
            enableBarcodeHardware(barcodeTriggerMode)
        }
        val filter = IntentFilter().apply {
            addAction("android.intent.action.SCANNER_BUTTON_DOWN")
            addAction("android.intent.action.SCANNER_BUTTON_UP")
            addAction("com.rfid.KEY_DOWN")
            addAction("com.rfid.KEY_UP")
            addAction("com.seuic.key.KEY_DOWN")
            addAction("com.seuic.key.KEY_UP")
            addAction("com.seuic.scanner.action.KEY_DOWN")
            addAction("com.seuic.scanner.action.KEY_UP")
            addAction("com.seuic.scanner.action.KEY_EVENT")
            addAction("android.intent.action.FUN_KEY")
            addAction("com.scanner.broadcast")
            addAction("com.android.scanner.broadcast")
            addAction("com.android.server.scannerservice.broadcast")
            addAction("com.seuic.scanner.action.SCANNER_RESULT")
            addAction("com.rfid.EPC_TAG")
            addAction("com.seuic.uhf.action.TAG_EPC")
            addAction("android.intent.action.TRIGGER_DOWN")
            addAction("android.intent.action.TRIGGER_UP")
            addAction("com.barcode.sendBroadcastKeyDown")
            addAction("com.barcode.sendBroadcastKeyUp")
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            registerReceiver(triggerReceiver, filter, Context.RECEIVER_EXPORTED)
        } else {
            registerReceiver(triggerReceiver, filter)
        }
    }

    override fun onPause() {
        super.onPause()
        setTriggerHeld(false, "onPause")
        stopBarcodeScan()
        try {
            unregisterReceiver(triggerReceiver)
        } catch (_: Exception) {}
    }

    override fun onDestroy() {
        triggerHeld = false
        uiHandler.removeCallbacks(flushTagBatchRunnable)
        synchronized(tagBatchLock) {
            pendingTagBatch.clear()
            tagBatchScheduled = false
        }
        scanSoundReady = false
        scanSoundId = 0
        try {
            mServiceDisableMethod?.invoke(mBarcodeAidlService)
            mBarcodeDisableMethod?.invoke(mBarcodeScanner)
            mBarcodeCloseMethod?.invoke(mBarcodeScanner)
        } catch (_: Throwable) {}
        mBarcodeScanner = null
        mBarcodeAidlService = null
        utouchDriver?.release()
        try {
            soundPool?.release()
        } catch (_: Throwable) {}
        soundPool = null
        try {
            toneGenerator?.release()
        } catch (_: Throwable) {}
        toneGenerator = null
        super.onDestroy()
    }

    private fun getPdaMachineId(): String {
        val raw = try {
            Settings.Secure.getString(contentResolver, Settings.Secure.ANDROID_ID) ?: ""
        } catch (_: Throwable) {
            ""
        }
        val clean = raw.trim().uppercase(Locale.US)
        if (clean.isNotEmpty()) return clean
        return (Build.MODEL ?: "PDA").replace(" ", "_").uppercase(Locale.US)
    }

    private fun hexToBytes(hex: String): ByteArray? {
        if (hex.isEmpty() || (hex.length and 1) != 0) return null
        val out = ByteArray(hex.length / 2)
        for (i in out.indices) {
            val v = hex.substring(i * 2, i * 2 + 2).toIntOrNull(16) ?: return null
            out[i] = v.toByte()
        }
        return out
    }

    private fun resolvePublicKeyModulusBytes(): ByteArray? {
        return try {
            val chunks = arrayOf(
                "557E38F52F40B7B34A92ECE640C82BB3F9F15B5E5A4F6BD480EEE9C043AD22D2C36A1E674F3EDD85F34AE0AB8DB33895733D0F8333CEBDFA2F0B30AC09F078FB",
                "9E71D0C777DEAA042EE7B572F95F87C6FAEBD4BB3C76BFD26B8807096E1782351814009900EE04324E8D6DC52FC6897C6FB4C694ABB107A5C5353E5BD128C59C",
                "CC78C50F1DC1E639C3BFF14118158DF9F10A63A4BDBBE63F0AA5F2E3A37CA5AE4943A4AD9393BB901B320DFE184C80DDD97DFD61EDD511062219D19F2D1159CF",
                "EDDB6A6635F40455F72CE7F71CC0DA35EE89C95227546C7CC664F593A85F0D0842378B669267B9B92B9C70483D62CE2A52465982A75BB3662B865AD10B9C591B"
            )
            val enc = hexToBytes(chunks.joinToString("")) ?: return null
            if (enc.size != 256) return null
            val mod = ByteArray(enc.size)
            for (i in enc.indices) {
                val mask = ((i * 73 + 0xA7) xor 0x5A) and 0xFF
                mod[i] = ((enc[i].toInt() and 0xFF) xor mask).toByte()
            }
            val expectedFp = hexToBytes("117D6978BE090AEBD695F149664EA778B846C30373A0C7A50F2FE088539FF9CE") ?: return null
            val actualFp = MessageDigest.getInstance("SHA-256").digest(mod)
            if (!MessageDigest.isEqual(actualFp, expectedFp)) return null
            mod
        } catch (_: Throwable) {
            null
        }
    }

    private fun derivePdaStoreKey(): ByteArray {
        val deviceId = getPdaMachineId()
        val mat = "WmsPda.Store.v3|$deviceId|117D6978BE090AEBD695F149664EA778B846C30373A0C7A50F2FE088539FF9CE"
        return MessageDigest.getInstance("SHA-256").digest(mat.toByteArray(Charsets.UTF_8))
    }

    private fun sealPdaStore(plaintext: String): String? {
        return try {
            val nonce = ByteArray(12)
            SecureRandom().nextBytes(nonce)
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(derivePdaStoreKey(), "AES"), GCMParameterSpec(128, nonce))
            val ct = cipher.doFinal(plaintext.toByteArray(Charsets.UTF_8))
            val combined = ByteArray(nonce.size + ct.size)
            System.arraycopy(nonce, 0, combined, 0, nonce.size)
            System.arraycopy(ct, 0, combined, nonce.size, ct.size)
            "WMP3:" + Base64.encodeToString(combined, Base64.NO_WRAP)
        } catch (_: Throwable) {
            null
        }
    }

    private fun openPdaStore(stored: String): String? {
        if (stored.isBlank()) return null
        if (!stored.startsWith("WMP3:")) return null
        return try {
            val combined = Base64.decode(stored.substring(5), Base64.DEFAULT)
            if (combined.size < 28) return null
            val nonce = combined.copyOfRange(0, 12)
            val ct = combined.copyOfRange(12, combined.size)
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(derivePdaStoreKey(), "AES"), GCMParameterSpec(128, nonce))
            String(cipher.doFinal(ct), Charsets.UTF_8)
        } catch (_: Throwable) {
            null
        }
    }

    private fun readPdaShadowLastSeenMs(): Long? {
        return try {
            val prefs = getSharedPreferences(prefsName, Context.MODE_PRIVATE)
            val raw = prefs.getString("pda_last_seen_utc", "") ?: ""
            val plain = openPdaStore(raw) ?: return null
            plain.trim().toLongOrNull()
        } catch (_: Throwable) {
            null
        }
    }

    private fun writePdaShadowLastSeenUtc(nowMs: Long) {
        try {
            val existing = readPdaShadowLastSeenMs()
            val best = if (existing != null && existing > nowMs) existing else nowMs
            val sealed = sealPdaStore(best.toString()) ?: return
            val prefs = getSharedPreferences(prefsName, Context.MODE_PRIVATE)
            prefs.edit().putString("pda_last_seen_utc", sealed).apply()
        } catch (_: Throwable) {
        }
    }

    private fun parseUtcIsoMillis(iso: String): Long? {
        val clean = iso.trim()
        if (clean.isEmpty()) return null
        val patterns = arrayOf("yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.SSS'Z'")
        for (p in patterns) {
            try {
                val sdf = SimpleDateFormat(p, Locale.US)
                sdf.timeZone = TimeZone.getTimeZone("UTC")
                val dt = sdf.parse(clean)
                if (dt != null) return dt.time
            } catch (_: Throwable) {
            }
        }
        return null
    }

    private fun deriveLicenseEnvelopeKey(): ByteArray {
        val modBytesRaw = resolvePublicKeyModulusBytes() ?: ByteArray(0)
        val modB64 = Base64.encodeToString(modBytesRaw, Base64.NO_WRAP)
        val a = intArrayOf(0x9A, 0x3F, 0xC1, 0x54, 0x28, 0xE7, 0x6B, 0x12, 0xD4, 0x09, 0x73, 0xBC, 0x45, 0x8E, 0xA1, 0x6D)
        val b = intArrayOf(0xF3, 0x52, 0x89, 0x1E, 0xC7, 0x40, 0x2A, 0xD5, 0x68, 0xB1, 0x3C, 0x94, 0x0F, 0xE2, 0x76, 0xAB)
        val prefix = "WMS_AES_GCM_V2:".toByteArray(Charsets.UTF_8)
        val modBytes = modB64.toByteArray(Charsets.UTF_8)
        val take = minOf(modBytes.size, 32)
        val mat = ByteArray(prefix.size + 32 + take)
        System.arraycopy(prefix, 0, mat, 0, prefix.size)
        var pos = prefix.size
        for (i in 0 until 16) {
            val x = a[i] xor 0x5C
            val bv = b[15 - i] and 0xFF
            val rot = ((bv shl 3) or (bv ushr 5)) and 0xFF
            val y = rot xor ((i * 29) and 0xFF)
            mat[pos++] = ((x + y) and 0xFF).toByte()
            mat[pos++] = ((x xor y) and 0xFF).toByte()
        }
        System.arraycopy(modBytes, 0, mat, pos, take)
        return MessageDigest.getInstance("SHA-256").digest(mat)
    }

    private fun normalizeDeviceTypePreserve(value: String): String {
        val up = value.trim().uppercase(Locale.US)
        return when (up) {
            "R3", "CHAINWAY", "CHAINWAY_R3" -> "CHAINWAY_R3"
            "H204", "R12", "CHAFON_H204" -> "CHAFON_H204"
            "PDA", "UTOUCH", "PDA_UTOUCH" -> "PDA_UTOUCH"
            else -> up
        }
    }

    private fun verifyPdaLicenseBase64(b64: String): Map<String, Any> {
        val deviceId = getPdaMachineId()
        val emptyMap = mapOf<String, Any>(
            "code" to -1,
            "deviceId" to deviceId,
            "licenseId" to "",
            "customer" to "",
            "deviceType" to "",
            "machineId" to "",
            "createdAt" to "",
            "expireDate" to ""
        )
        if (b64.isBlank()) return emptyMap
        return try {
            val trimmedInput = b64.trim().removePrefix("\uFEFF").trim()
            val plain: String = if (trimmedInput.startsWith("{")) {
                trimmedInput
            } else {
                val data = Base64.decode(trimmedInput, Base64.DEFAULT)
                val header = byteArrayOf('W'.code.toByte(), 'M'.code.toByte(), 'S'.code.toByte(), 'L'.code.toByte(), 0x02, 0x00)
                val isEnvelope = data.size >= 36 && (0 until 6).all { data[it] == header[it] }
                if (isEnvelope) {
                    val nonce = data.copyOfRange(6, 18)
                    val tag = data.copyOfRange(18, 34)
                    val ct = data.copyOfRange(34, data.size)
                    val ctWithTag = ByteArray(ct.size + tag.size)
                    System.arraycopy(ct, 0, ctWithTag, 0, ct.size)
                    System.arraycopy(tag, 0, ctWithTag, ct.size, tag.size)
                    val aesKey = deriveLicenseEnvelopeKey()
                    val cipher = Cipher.getInstance("AES/GCM/NoPadding")
                    cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(aesKey, "AES"), GCMParameterSpec(128, nonce))
                    cipher.updateAAD(header)
                    String(cipher.doFinal(ctWithTag), Charsets.UTF_8)
                } else {
                    val decodedStr = String(data, Charsets.UTF_8).removePrefix("\uFEFF").trim()
                    if (!decodedStr.startsWith("{")) return emptyMap
                    decodedStr
                }
            }
            val obj = JSONObject(plain)
            val licenseId = obj.optString("licenseId", "").trim()
            val customer = obj.optString("customer", "").trim()
            val rawDeviceType = obj.optString("deviceType", "")
            val deviceType = normalizeDeviceTypePreserve(rawDeviceType)
            val machineId = obj.optString("machineId", "").trim().uppercase(Locale.US)
            val createdAt = obj.optString("createdAt", "").trim()
            val expireDate = obj.optString("expireDate", "").trim()
            val signature = obj.optString("signature", "").trim()
            if (machineId.isEmpty() || signature.isEmpty()) return emptyMap

            val modBytes = resolvePublicKeyModulusBytes() ?: return emptyMap
            val mod = BigInteger(1, modBytes)
            val exp = BigInteger(1, byteArrayOf(0x01, 0x00, 0x01))
            val pubKey = KeyFactory.getInstance("RSA").generatePublic(RSAPublicKeySpec(mod, exp))
            val fields = listOf("WMS_LIC_V1", licenseId, customer, deviceType, machineId, createdAt, expireDate)
            val payload = fields.joinToString(".") { f ->
                Base64.encodeToString(f.toByteArray(Charsets.UTF_8), Base64.NO_WRAP)
            }
            val verifier = Signature.getInstance("SHA256withRSA")
            verifier.initVerify(pubKey)
            verifier.update(payload.toByteArray(Charsets.UTF_8))
            val sigOk = verifier.verify(Base64.decode(signature, Base64.DEFAULT))
            if (!sigOk) return emptyMap

            val allowedType = deviceType.isEmpty() ||
                deviceType == "PDA_UTOUCH" ||
                deviceType == "WMS" ||
                deviceType == "WMS_ONLY" ||
                deviceType == "WMS_POS" ||
                deviceType == "WMS_NOPRINT" ||
                deviceType == "WMS_PRINT" ||
                deviceType == "WMS_DESKTOP" ||
                deviceType == "WMS_FULL"
            val code = if (!allowedType || machineId != deviceId) {
                2
            } else {
                val today = SimpleDateFormat("yyyy-MM-dd", Locale.US).format(Date())
                if (expireDate.length != 10 || expireDate < today) 1 else 0
            }
            mapOf(
                "code" to code,
                "deviceId" to deviceId,
                "licenseId" to licenseId,
                "customer" to customer,
                "deviceType" to deviceType,
                "machineId" to machineId,
                "createdAt" to createdAt,
                "expireDate" to expireDate
            )
        } catch (_: Throwable) {
            emptyMap
        }
    }

    private fun verifyAppLicenseV2Signature(
        licenseKey: String,
        customer: String,
        productCode: String,
        machineId: String,
        expireDate: String,
        issuedAtUtc: String,
        offlineUntilUtc: String,
        offlineGraceDays: Int,
        signature: String
    ): Boolean {
        if (signature.isBlank()) return false
        return try {
            val modBytes = resolvePublicKeyModulusBytes() ?: return false
            val mod = BigInteger(1, modBytes)
            val exp = BigInteger(1, byteArrayOf(0x01, 0x00, 0x01))
            val pubKey = KeyFactory.getInstance("RSA").generatePublic(RSAPublicKeySpec(mod, exp))
            fun b64(s: String): String = Base64.encodeToString(s.toByteArray(Charsets.UTF_8), Base64.NO_WRAP)
            val payload = listOf(
                "WMS_APP_LIC_V2",
                b64(licenseKey),
                b64(customer),
                b64(productCode),
                b64(machineId),
                b64(expireDate),
                b64(issuedAtUtc),
                b64(offlineUntilUtc),
                offlineGraceDays.toString()
            ).joinToString("|")
            val verifier = Signature.getInstance("SHA256withRSA")
            verifier.initVerify(pubKey)
            verifier.update(payload.toByteArray(Charsets.UTF_8))
            verifier.verify(Base64.decode(signature.trim(), Base64.DEFAULT))
        } catch (_: Throwable) {
            false
        }
    }

    private fun verifyOnlineLicenseJson(rawJson: String): Map<String, Any> {
        val deviceId = getPdaMachineId()
        val emptyMap = mapOf<String, Any>(
            "code" to -1,
            "deviceId" to deviceId,
            "licenseId" to "",
            "licenseKey" to "",
            "customer" to "",
            "deviceType" to "",
            "machineId" to "",
            "createdAt" to "",
            "expireDate" to "",
            "source" to "online"
        )
        if (rawJson.isBlank()) return emptyMap
        return try {
            val obj = JSONObject(rawJson)
            val licenseKey = obj.optString("licenseKey", "").trim().uppercase(Locale.US)
            val customer = obj.optString("customer", "").trim()
            val productCode = obj.optString("productCode", "").trim()
            val machineId = obj.optString("machineId", "").trim().uppercase(Locale.US)
            val expireDate = obj.optString("expireDate", "").trim()
            val issuedAtUtc = obj.optString("issuedAtUtc", "").trim()
            val offlineUntilUtc = obj.optString("offlineUntilUtc", "").trim()
            val offlineGraceDays = obj.optInt("offlineGraceDays", 7)
            val signature = obj.optString("signature", "").trim()

            if (licenseKey.isEmpty() || machineId.isEmpty() || signature.isEmpty()) return emptyMap
            val sigOk = verifyAppLicenseV2Signature(
                licenseKey,
                customer,
                productCode,
                machineId,
                expireDate,
                issuedAtUtc,
                offlineUntilUtc,
                offlineGraceDays,
                signature
            )
            if (!sigOk) return emptyMap

            val nowMs = System.currentTimeMillis()
            val shadowLastSeen = readPdaShadowLastSeenMs()
            val clockRolledBack = shadowLastSeen != null && nowMs < shadowLastSeen - 2L * 3600L * 1000L
            val offlineUntilMs = parseUtcIsoMillis(offlineUntilUtc)
            val offlineExpired = offlineUntilMs != null && nowMs > offlineUntilMs

            val code = when {
                machineId != deviceId -> 2
                clockRolledBack || offlineExpired -> 1
                expireDate.length == 10 -> {
                    val today = SimpleDateFormat("yyyy-MM-dd", Locale.US).format(Date())
                    if (expireDate < today) 1 else 0
                }
                else -> -1
            }
            if (code == 0) {
                writePdaShadowLastSeenUtc(nowMs)
            }
            mapOf(
                "code" to code,
                "deviceId" to deviceId,
                "licenseId" to licenseKey,
                "licenseKey" to licenseKey,
                "customer" to customer,
                "deviceType" to productCode,
                "machineId" to machineId,
                "createdAt" to issuedAtUtc,
                "expireDate" to expireDate,
                "source" to "online"
            )
        } catch (_: Throwable) {
            emptyMap
        }
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (isTriggerKeyEvent(event)) {
            if (event.action == KeyEvent.ACTION_DOWN) {
                if (event.repeatCount == 0) {
                    setTriggerHeld(true, "key_${event.keyCode}")
                }
                return true
            } else if (event.action == KeyEvent.ACTION_UP) {
                setTriggerHeld(false, "key_${event.keyCode}")
                return true
            }
        }
        return super.dispatchKeyEvent(event)
    }
}
