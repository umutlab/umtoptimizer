adb shell settings put global force_hw_ui true
adb shell setprop debug.composition.type hardware
adb shell setprop debug.sf.enable_hwc_vds true
adb shell setprop debug.sf.predict_hwc_composition_strategy 1
adb shell setprop debug.sf.disable_hwc 0
adb shell setprop debug.sf.hwinterpolation 1
adb shell setprop debug.gl.hw 1
adb shell setprop debug.hwui.force_hw_layers 1
adb shell setprop debug.hwui.use_hw_layers 1
adb shell setprop debug.hwc.compose_level 1
adb shell setprop debug.hwc.bq_count 3
adb shell settings put global hardware_accelerated_video_decode 1
adb shell settings put global hardware_accelerated_video_encode 1
adb shell setprop debug.sf.vsync.native 1