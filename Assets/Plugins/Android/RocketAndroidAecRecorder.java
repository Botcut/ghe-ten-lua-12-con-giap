package com.ghetenlua.voice;

import android.content.Context;
import android.media.AudioDeviceInfo;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.media.audiofx.AcousticEchoCanceler;
import android.media.audiofx.NoiseSuppressor;
import android.os.Build;
import android.util.Log;

import java.util.List;

/**
 * Native Android Hardware Acoustic Echo Cancellation (AEC) + Noise Suppressor (NS)
 * voice capture engine for "Bài Nhân Phẩm".
 *
 * Uses MediaRecorder.AudioSource.VOICE_COMMUNICATION + AudioManager.MODE_IN_COMMUNICATION
 * with smart headset/speakerphone routing (API 24-35) so the Android Audio HAL subtracts
 * phone speaker output (game SFX/BGM + teammates' voices) BEFORE audio reaches Unity!
 */
public final class RocketAndroidAecRecorder {
    private static final String TAG = "GheTenLuaAec";
    private static final int RING_CAPACITY_BYTES = 16000 * 2 * 2; // ~2 seconds @ 16kHz PCM16

    private AudioManager audioManager;
    private AudioRecord audioRecord;
    private AcousticEchoCanceler echoCanceler;
    private NoiseSuppressor noiseSuppressor;
    private Thread readerThread;
    private volatile boolean running = false;

    private int actualSampleRate = 16000;
    private boolean hardwareAecEnabled = false;
    private boolean hardwareNsEnabled = false;
    private int savedAudioMode = AudioManager.MODE_NORMAL;
    private boolean savedSpeakerphone = false;
    private boolean audioModeChanged = false;

    private final Object ringLock = new Object();
    private final byte[] ringBuffer = new byte[RING_CAPACITY_BYTES];
    private int ringReadPos = 0;
    private int ringWritePos = 0;
    private int ringAvailable = 0;

    public boolean start(Context context) {
        if (running) return true;
        if (context == null) return false;

        try {
            audioManager = (AudioManager) context.getSystemService(Context.AUDIO_SERVICE);
            configureCommunicationRouting();

            int[] preferredRates = new int[]{16000, 48000, 12000};
            AudioRecord created = null;
            int chosenRate = 16000;
            int chosenBufBytes = 4096;

            for (int rate : preferredRates) {
                int minBuf = AudioRecord.getMinBufferSize(
                        rate,
                        AudioFormat.CHANNEL_IN_MONO,
                        AudioFormat.ENCODING_PCM_16BIT);
                if (minBuf <= 0) continue;
                int bufSize = Math.max(minBuf * 2, rate / 5 * 2); // >= 200ms buffer
                try {
                    AudioRecord candidate = new AudioRecord(
                            MediaRecorder.AudioSource.VOICE_COMMUNICATION,
                            rate,
                            AudioFormat.CHANNEL_IN_MONO,
                            AudioFormat.ENCODING_PCM_16BIT,
                            bufSize);
                    if (candidate.getState() == AudioRecord.STATE_INITIALIZED) {
                        created = candidate;
                        chosenRate = rate;
                        chosenBufBytes = bufSize;
                        break;
                    }
                    candidate.release();
                } catch (Throwable ignored) {
                }
            }

            if (created == null) {
                restoreAudioRouting();
                Log.w(TAG, "Unable to initialize VOICE_COMMUNICATION AudioRecord.");
                return false;
            }

            audioRecord = created;
            actualSampleRate = chosenRate;
            int sessionId = audioRecord.getAudioSessionId();

            hardwareAecEnabled = false;
            try {
                if (AcousticEchoCanceler.isAvailable()) {
                    echoCanceler = AcousticEchoCanceler.create(sessionId);
                    if (echoCanceler != null) {
                        echoCanceler.setEnabled(true);
                        hardwareAecEnabled = echoCanceler.getEnabled();
                    }
                }
            } catch (Throwable t) {
                Log.w(TAG, "Hardware AEC attach failed: " + t.getMessage());
            }

            hardwareNsEnabled = false;
            try {
                if (NoiseSuppressor.isAvailable()) {
                    noiseSuppressor = NoiseSuppressor.create(sessionId);
                    if (noiseSuppressor != null) {
                        noiseSuppressor.setEnabled(true);
                        hardwareNsEnabled = noiseSuppressor.getEnabled();
                    }
                }
            } catch (Throwable t) {
                Log.w(TAG, "Hardware NS attach failed: " + t.getMessage());
            }

            synchronized (ringLock) {
                ringReadPos = 0;
                ringWritePos = 0;
                ringAvailable = 0;
            }

            audioRecord.startRecording();
            running = true;

            final int chunkBytes = Math.max(640, Math.min(chosenBufBytes / 2, (chosenRate / 25) * 2)); // ~40ms chunks
            readerThread = new Thread(new Runnable() {
                @Override
                public void run() {
                    try {
                        android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_URGENT_AUDIO);
                    } catch (Throwable ignored) {
                    }
                    byte[] localBuf = new byte[chunkBytes];
                    while (running) {
                        AudioRecord rec = audioRecord;
                        if (rec == null) break;
                        int read = 0;
                        try {
                            read = rec.read(localBuf, 0, localBuf.length);
                        } catch (Throwable t) {
                            break;
                        }
                        if (read > 0) {
                            writeRing(localBuf, read);
                        } else if (read < 0) {
                            break;
                        }
                    }
                }
            }, "GheTenLua-AecMicThread");
            readerThread.start();

            Log.i(TAG, "Started Android VOICE_COMMUNICATION mic @ " + actualSampleRate
                    + "Hz | HW_AEC=" + hardwareAecEnabled + " | HW_NS=" + hardwareNsEnabled);
            return true;
        } catch (Throwable ex) {
            Log.e(TAG, "start() failed: " + ex.getMessage());
            stop();
            return false;
        }
    }

    public void stop() {
        running = false;
        Thread t = readerThread;
        readerThread = null;
        if (t != null) {
            try {
                t.join(350);
            } catch (InterruptedException ignored) {
            }
        }

        if (echoCanceler != null) {
            try {
                echoCanceler.setEnabled(false);
                echoCanceler.release();
            } catch (Throwable ignored) {
            }
            echoCanceler = null;
        }
        hardwareAecEnabled = false;

        if (noiseSuppressor != null) {
            try {
                noiseSuppressor.setEnabled(false);
                noiseSuppressor.release();
            } catch (Throwable ignored) {
            }
            noiseSuppressor = null;
        }
        hardwareNsEnabled = false;

        if (audioRecord != null) {
            try {
                if (audioRecord.getRecordingState() == AudioRecord.RECORDSTATE_RECORDING) {
                    audioRecord.stop();
                }
                audioRecord.release();
            } catch (Throwable ignored) {
            }
            audioRecord = null;
        }

        synchronized (ringLock) {
            ringReadPos = 0;
            ringWritePos = 0;
            ringAvailable = 0;
        }

        restoreAudioRouting();
    }

    public int getActualSampleRate() {
        return actualSampleRate;
    }

    public boolean isHardwareAecEnabled() {
        return hardwareAecEnabled;
    }

    public boolean isHardwareNsEnabled() {
        return hardwareNsEnabled;
    }

    public boolean isRunning() {
        return running;
    }

    /**
     * Non-blocking poll invoked from Unity main thread Update().
     * Returns an even number of PCM16 little-endian bytes (or null if no audio ready).
     */
    public byte[] pollPcmBytes(int maxBytes) {
        synchronized (ringLock) {
            if (ringAvailable < 2) return null;
            int toRead = Math.min(ringAvailable, Math.max(2, maxBytes));
            toRead &= ~1; // align to 16-bit PCM sample boundary
            if (toRead <= 0) return null;

            byte[] out = new byte[toRead];
            int first = Math.min(toRead, RING_CAPACITY_BYTES - ringReadPos);
            System.arraycopy(ringBuffer, ringReadPos, out, 0, first);
            if (toRead > first) {
                System.arraycopy(ringBuffer, 0, out, first, toRead - first);
            }
            ringReadPos = (ringReadPos + toRead) % RING_CAPACITY_BYTES;
            ringAvailable -= toRead;
            return out;
        }
    }

    private void writeRing(byte[] src, int len) {
        synchronized (ringLock) {
            if (len >= RING_CAPACITY_BYTES) {
                int start = len - RING_CAPACITY_BYTES;
                System.arraycopy(src, start, ringBuffer, 0, RING_CAPACITY_BYTES);
                ringReadPos = 0;
                ringWritePos = 0;
                ringAvailable = RING_CAPACITY_BYTES;
                return;
            }
            int overflow = (ringAvailable + len) - RING_CAPACITY_BYTES;
            if (overflow > 0) {
                overflow = (overflow + 1) & ~1;
                ringReadPos = (ringReadPos + overflow) % RING_CAPACITY_BYTES;
                ringAvailable = Math.max(0, ringAvailable - overflow);
            }
            int first = Math.min(len, RING_CAPACITY_BYTES - ringWritePos);
            System.arraycopy(src, 0, ringBuffer, ringWritePos, first);
            if (len > first) {
                System.arraycopy(src, first, ringBuffer, 0, len - first);
            }
            ringWritePos = (ringWritePos + len) % RING_CAPACITY_BYTES;
            ringAvailable += len;
        }
    }

    @SuppressWarnings("deprecation")
    private void configureCommunicationRouting() {
        if (audioManager == null) return;
        try {
            savedAudioMode = audioManager.getMode();
            savedSpeakerphone = audioManager.isSpeakerphoneOn();
            audioManager.setMode(AudioManager.MODE_IN_COMMUNICATION);
            audioModeChanged = true;

            if (Build.VERSION.SDK_INT >= 31) {
                List<AudioDeviceInfo> devices = audioManager.getAvailableCommunicationDevices();
                AudioDeviceInfo preferredHeadset = null;
                AudioDeviceInfo builtinSpeaker = null;
                if (devices != null) {
                    for (AudioDeviceInfo d : devices) {
                        int type = d.getType();
                        if (type == AudioDeviceInfo.TYPE_WIRED_HEADSET
                                || type == AudioDeviceInfo.TYPE_USB_HEADSET
                                || type == AudioDeviceInfo.TYPE_BLUETOOTH_SCO
                                || type == 26 /* TYPE_BLE_HEADSET */) {
                            preferredHeadset = d;
                            break;
                        }
                        if (type == AudioDeviceInfo.TYPE_BUILTIN_SPEAKER) {
                            builtinSpeaker = d;
                        }
                    }
                }
                AudioDeviceInfo chosen = preferredHeadset != null ? preferredHeadset : builtinSpeaker;
                if (chosen != null) {
                    audioManager.setCommunicationDevice(chosen);
                }
            } else {
                // Keep loudspeaker active unless wired/BT headset is attached
                boolean hasHeadset = audioManager.isWiredHeadsetOn() || audioManager.isBluetoothScoOn();
                audioManager.setSpeakerphoneOn(!hasHeadset);
            }
        } catch (Throwable t) {
            Log.w(TAG, "AudioManager routing warning: " + t.getMessage());
        }
    }

    @SuppressWarnings("deprecation")
    private void restoreAudioRouting() {
        if (audioManager == null || !audioModeChanged) return;
        audioModeChanged = false;
        try {
            if (Build.VERSION.SDK_INT >= 31) {
                audioManager.clearCommunicationDevice();
            } else {
                audioManager.setSpeakerphoneOn(savedSpeakerphone);
            }
            audioManager.setMode(savedAudioMode);
        } catch (Throwable ignored) {
        }
    }
}
