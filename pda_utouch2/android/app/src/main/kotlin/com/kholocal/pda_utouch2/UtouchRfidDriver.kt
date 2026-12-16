package com.kholocal.pda_utouch2

import android.content.Context
import android.os.Handler
import android.os.Looper
import com.seuic.uhf.EPC
import com.seuic.uhf.IReadTagsListener
import com.seuic.uhf.UHFService
import java.util.concurrent.ConcurrentHashMap

class UtouchRfidDriver(
    private val context: Context,
    initialPower: Int = 30,
    private val onTagScanned: (String, Int) -> Unit
) {
    private val mainHandler = Handler(Looper.getMainLooper())
    private val lastSeenMap = ConcurrentHashMap<String, Long>()

    @Volatile
    private var desiredScanning = false
    @Volatile
    private var isScanning = false
    @Volatile
    private var continuousMode = false
    @Volatile
    private var targetEpcFilter: Set<String> = emptySet()
    @Volatile
    private var targetPower = initialPower.coerceIn(5, 33)
    private var uhfDevice: UHFService? = null
    private var pollThread: Thread? = null
    private var tagListener: IReadTagsListener? = null

    fun setContinuousMode(enabled: Boolean, targetEpcs: List<String>? = null) {
        val nextFilter = if (enabled && targetEpcs != null) {
            targetEpcs.map { it.replace(" ", "").trim().uppercase() }.filter { it.isNotEmpty() }.toHashSet()
        } else {
            emptySet()
        }
        targetEpcFilter = nextFilter
        if (continuousMode != enabled) {
            continuousMode = enabled
            lastSeenMap.clear()
        }
    }

    @Synchronized
    fun clearTagCache() {
        lastSeenMap.clear()
        try {
            uhfDevice?.setParameters(UHFService.PARAMETER_CLEAR_EPCLIST, 1)
        } catch (_: Throwable) {}
    }

    private fun emitTag(rawEpc: String?, rssi: Int) {
        if (!desiredScanning || !isScanning) return
        val epc = rawEpc?.replace(" ", "")?.trim()?.uppercase()
        if (epc.isNullOrEmpty()) return
        val now = System.currentTimeMillis()
        if (continuousMode) {
            val filter = targetEpcFilter
            if (filter.isNotEmpty() && !filter.contains(epc)) return
            val prev = lastSeenMap[epc]
            if (prev != null && now - prev < 100L) return
            lastSeenMap[epc] = now
            mainHandler.post {
                if (desiredScanning && isScanning) {
                    onTagScanned(epc, rssi)
                }
            }
        } else {
            val prev = lastSeenMap.putIfAbsent(epc, now)
            if (prev == null) {
                mainHandler.post {
                    if (desiredScanning && isScanning) {
                        onTagScanned(epc, rssi)
                    }
                }
            }
        }
    }

    fun isHardwareOpen(): Boolean {
        val dev = uhfDevice ?: return false
        return try {
            dev.isOpen
        } catch (_: Throwable) {
            true
        }
    }

    @Synchronized
    fun setPower(powerDbm: Int): Boolean {
        val clamped = powerDbm.coerceIn(5, 33)
        targetPower = clamped
        if (!ensureReady()) return false
        val dev = uhfDevice ?: return false
        return try {
            dev.setPower(clamped)
        } catch (_: Throwable) {
            false
        }
    }

    @Synchronized
    fun getPower(): Int {
        val dev = uhfDevice ?: return targetPower
        return try {
            val current = dev.power
            if (current in 5..33) current else targetPower
        } catch (_: Throwable) {
            targetPower
        }
    }

    fun getTemperature(): String {
        val dev = uhfDevice ?: return ""
        return try {
            dev.temperature ?: ""
        } catch (_: Throwable) {
            ""
        }
    }

    @Synchronized
    fun ensureReady(): Boolean {
        val existing = uhfDevice
        if (existing != null) {
            val openState = try {
                existing.isOpen
            } catch (_: Throwable) {
                true
            }
            if (openState) return true
        }
        return initialize()
    }

    private fun initialize(): Boolean {
        return try {
            val dev = try {
                UHFService.getInstance(context)
            } catch (_: Throwable) {
                UHFService.getInstance()
            } ?: return false

            val opened = dev.open()
            if (!opened) return false

            try {
                dev.setParameters(UHFService.PARAMETER_CLEAR_EPCLIST_WHEN_START_INVENTORY, 1)
            } catch (_: Throwable) {}

            try {
                dev.setPower(targetPower)
            } catch (_: Throwable) {}

            val listener = IReadTagsListener { epcList ->
                if (desiredScanning && isScanning && epcList != null) {
                    for (item in epcList) {
                        try {
                            emitTag(item.getId(), item.rssi.toInt())
                        } catch (_: Throwable) {}
                    }
                }
            }
            try {
                dev.registerReadTags(listener)
                tagListener = listener
            } catch (_: Throwable) {}

            uhfDevice = dev
            true
        } catch (_: Throwable) {
            uhfDevice = null
            false
        }
    }

    fun requestStartInventory(): Boolean {
        desiredScanning = true
        return startInventoryInternal()
    }

    @Synchronized
    private fun startInventoryInternal(): Boolean {
        if (!desiredScanning) return false
        if (isScanning) return true
        if (!ensureReady()) return false
        if (!desiredScanning) return false
        lastSeenMap.clear()

        val dev = uhfDevice ?: return false
        return try {
            try {
                dev.setParameters(UHFService.PARAMETER_CLEAR_EPCLIST, 1)
            } catch (_: Throwable) {}

            var started = dev.inventoryStart()
            if (!started && desiredScanning) {
                dev.open()
                try {
                    dev.setPower(targetPower)
                } catch (_: Throwable) {}
                started = dev.inventoryStart()
            }
            if (!desiredScanning) {
                try {
                    dev.inventoryStop()
                } catch (_: Throwable) {}
                isScanning = false
                return false
            }
            if (started) {
                isScanning = true
                startPolling(dev)
                true
            } else {
                val singleEpc = EPC()
                if (desiredScanning && dev.inventoryOnce(singleEpc, 80)) {
                    isScanning = true
                    emitTag(singleEpc.getId(), singleEpc.rssi.toInt())
                    true
                } else {
                    false
                }
            }
        } catch (_: Throwable) {
            false
        }
    }

    private fun startPolling(dev: UHFService) {
        pollThread?.interrupt()
        val t = Thread {
            while (desiredScanning && isScanning) {
                try {
                    val tags: List<EPC>? = dev.tagIDs
                    if (desiredScanning && isScanning && tags != null && tags.isNotEmpty()) {
                        for (item in tags) {
                            if (!desiredScanning || !isScanning) break
                            emitTag(item.getId(), item.rssi.toInt())
                        }
                        if (continuousMode) {
                            try {
                                dev.setParameters(UHFService.PARAMETER_CLEAR_EPCLIST, 1)
                            } catch (_: Throwable) {}
                        }
                    }
                    Thread.sleep(if (continuousMode) 100 else 40)
                } catch (_: InterruptedException) {
                    break
                } catch (_: Throwable) {
                    try {
                        Thread.sleep(60)
                    } catch (_: InterruptedException) {
                        break
                    }
                }
            }
        }
        t.isDaemon = true
        t.start()
        pollThread = t
    }

    fun requestStopInventory() {
        desiredScanning = false
        isScanning = false
        mainHandler.removeCallbacksAndMessages(null)
        try {
            pollThread?.interrupt()
        } catch (_: Throwable) {}
        stopInventoryInternal()
    }

    @Synchronized
    private fun stopInventoryInternal() {
        isScanning = false
        try {
            pollThread?.interrupt()
        } catch (_: Throwable) {}
        pollThread = null
        try {
            uhfDevice?.inventoryStop()
        } catch (_: Throwable) {}
        lastSeenMap.clear()
    }

    @Synchronized
    fun release() {
        requestStopInventory()
        try {
            tagListener?.let { uhfDevice?.unregisterReadTags(it) }
        } catch (_: Throwable) {}
        tagListener = null
        try {
            uhfDevice?.close()
        } catch (_: Throwable) {}
        uhfDevice = null
    }
}
