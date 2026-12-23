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
import org.json.JSONObject
import java.lang.reflect.Method
import java.lang.reflect.Proxy
import java.math.BigInteger
import java.security.KeyFactory
import java.security.MessageDigest
import java.security.Signature
import java.security.spec.RSAPublicKeySpec
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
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
                    val onlineJson = prefs.getString("pda_online_license_json", "") ?: ""
                    val b64 = prefs.getString("pda_license_b64", "") ?: ""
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
                        prefs.edit().putString("pda_license_b64", b64).apply()
                    }
                    result.success(res)
                }
                "saveOnlineLicense" -> {
                    var licenseKey = (call.argument<String>("licenseKey") ?: "").trim()
                    var customer = (call.argument<String>("customer") ?: "").trim()
                    var productCode = (call.argument<String>("productCode") ?: "").trim()
                    var expireDate = (call.argument<String>("expireDate") ?: "").trim()
                    val certificateB64 = (call.argument<String>("certificateB64") ?: "").trim()
                    val machineId = getPdaMachineId()
                    if (certificateB64.isNotEmpty()) {
                        val certRes = verifyPdaLicenseBase64(certificateB64)
                        if ((certRes["code"] as? Int) == 0) {
                            prefs.edit().putString("pda_license_b64", certificateB64).apply()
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
                    val rawJson = obj.toString()
                    val res = verifyOnlineLicenseJson(rawJson)
                    if ((res["code"] as? Int) == 0) {
                        prefs.edit().putString("pda_online_license_json", rawJson).apply()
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

    private fun deriveLicenseEnvelopeKey(): ByteArray {
        val modB64 = "qNRbLb4OsE//8Dd2Cc7UB5QryBZbsdy4pXyiwLobTfZeIB2f/lD6GaZIGxvklafBfse86xJQ6vbquVuMkKZ3PyMb818m0G24W8UuIvCZOLLXcYez/cjI/o7aDMnXYa3RRR7DIXHA425bT9a1BiDWaKI0tbxK7xBpQEcVu4g+ChixUiZXDA9hRfZdqlHRk/LNHFBwbDzF0dOvtzlj2kpKClsJJ9WifRyMzrB2zvHqnw1UB86JTMvGimcrOj80x9aL0DHJfuR6Q2kCjvwnlYblwUOTGtpmapvQo7Z+O5GpomyfvcheY8neZb7eS7iUBBG+H3yqKsaFJCoudPGx0goWHw=="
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

            val modB64 = "qNRbLb4OsE//8Dd2Cc7UB5QryBZbsdy4pXyiwLobTfZeIB2f/lD6GaZIGxvklafBfse86xJQ6vbquVuMkKZ3PyMb818m0G24W8UuIvCZOLLXcYez/cjI/o7aDMnXYa3RRR7DIXHA425bT9a1BiDWaKI0tbxK7xBpQEcVu4g+ChixUiZXDA9hRfZdqlHRk/LNHFBwbDzF0dOvtzlj2kpKClsJJ9WifRyMzrB2zvHqnw1UB86JTMvGimcrOj80x9aL0DHJfuR6Q2kCjvwnlYblwUOTGtpmapvQo7Z+O5GpomyfvcheY8neZb7eS7iUBBG+H3yqKsaFJCoudPGx0goWHw=="
            val expB64 = "AQAB"
            val mod = BigInteger(1, Base64.decode(modB64, Base64.DEFAULT))
            val exp = BigInteger(1, Base64.decode(expB64, Base64.DEFAULT))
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

            val allowedType = deviceType.isEmpty() || deviceType == "PDA_UTOUCH" || deviceType == "WMS_DESKTOP"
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
            val licenseKey = obj.optString("licenseKey", "").trim()
            val customer = obj.optString("customer", "").trim()
            val productCode = obj.optString("productCode", "").trim()
            val machineId = obj.optString("machineId", "").trim().uppercase(Locale.US)
            val expireDate = obj.optString("expireDate", "").trim()
            val code = when {
                machineId.isNotEmpty() && machineId != deviceId -> 2
                expireDate.length == 10 -> {
                    val today = SimpleDateFormat("yyyy-MM-dd", Locale.US).format(Date())
                    if (expireDate < today) 1 else if (licenseKey.isNotEmpty() || productCode.isNotEmpty()) 0 else -1
                }
                licenseKey.isNotEmpty() -> 0
                else -> -1
            }
            mapOf(
                "code" to code,
                "deviceId" to deviceId,
                "licenseId" to licenseKey,
                "licenseKey" to licenseKey,
                "customer" to customer,
                "deviceType" to productCode,
                "machineId" to machineId,
                "createdAt" to "",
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
