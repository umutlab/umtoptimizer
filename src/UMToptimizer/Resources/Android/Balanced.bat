adb shell settings put global burn_in_protection 1
adb shell settings put global enable_freeform_support 1
adb shell settings put global game_low_latency_mode 1

adb shell settings put system multicore_packet_scheduler 1
adb shell setprop debug.cpurend.vsync false
adb shell settings put global apm_enhancement_enabled 1
adb shell device_config put activity_manager uses_weight true
adb shell setprop debug.OVRManager.cpuLevel 2
adb shell setprop debug.cpuprio 20
adb shell setprop debug.mtk_tflite.target_nnapi 33
adb shell setprop debug.disable_sched_boost false
adb shell setprop debug.enable.gamed 1
adb shell setprop debug.enable.hwacc 1
adb shell setprop debug.smart_scheduling 1
adb shell setprop debug.qcom.hw_haplite 1
adb shell setprop debug.qcom.hspm.enabled 1
adb shell setprop debug.syncopts 1
adb shell setprop debug.multicore.processing 1
adb shell setprop debug.use_app_native 1
adb shell setprop debug.performance.cap 100
adb shell setprop debug.performance.disturb false
adb shell setprop debug.sched.colocate.enable 1
adb shell setprop debug.singlecore.processing 0
adb shell settings put system thread_priority_highest FOREGROUND
adb shell setprop debug.qualcomm.perf_coex 1
adb shell setprop debug.gpu.render.async true
adb shell settings put global uclamp_min_high_scheduling_group 25
adb shell settings put global uclamp_min_top_app 30
adb shell settings put global uclamp_min_latency_sensitive 40
adb shell settings put global cpu_gpu_render_bridge_mode 1
adb shell settings put --user 0 system tran_cpupower_mode 0

adb shell settings put system mcf_continuity 0
adb shell settings put system mcf_continuity_permission_denied 1
adb shell settings put system mcf_permission_denied 1
adb shell settings put system gearhead:driving_mode_settings_enabled 0
adb shell settings put secure assistant 0
adb shell settings put secure smartspace 0
adb shell settings put global google_core_control 0
adb shell settings put global hotword_detection_enabled 0
adb shell settings put system nearby_scanning_permission_allowed 0
adb shell settings put system nearby_scanning_enabled 0
adb shell settings put system master_motion 0
adb shell settings put system motion_engine 0
adb shell settings put system air_motion_engine 0
adb shell settings put system air_motion_wake_up 0
adb shell settings put secure game_home_enable 0
adb shell settings put secure gamesdk_version 0
adb shell settings put secure game_bixby_block 1
adb shell settings put global bixby_pregranted_permissions 0
adb shell settings put system remote_control 0
adb shell settings put global master_sync_status 0
adb shell settings put secure screensaver_activate_on_dock 0
adb shell settings put secure screensaver_activate_on_sleep 0
adb shell settings put secure screensaver_enabled 0
adb shell settings put system oneplus_lab_feature_key 1
adb shell settings put system lab_options_visible 1

adb shell settings put secure game_auto_temperature_control 1
adb shell settings put system vivo_gamethermal_switch 1
adb shell setprop debug.heat_suppression 1
adb shell setprop debug.cpu.cooling.callback_freq_limit 0
adb shell setprop debug.gpu.cooling.callback_freq_limit 0
adb shell setprop debug.disable.sched.pre_cooling false
adb shell setprop debug.thermal_zone.display_hotplug_control 2
adb shell setprop debug.thermal_zone.battery_hotplug_control 2
adb shell setprop debug.thermal_zone.cpu_hotplug_control 0
adb shell setprop debug.thermal_zone.gpu_hotplug_control 0
adb shell settings put system heat_cooldown_schedule 30s
adb shell settings put global thermal_policy_core_lock 0

adb shell setprop debug.sqlite.journalmode OFF
adb shell setprop debug.performance_schema_digests_size 0
adb shell setprop debug.strncmp.property 1
adb shell setprop debug.sqlite.syncmode NORMAL
adb shell setprop debug.sqlite.mmap_size 2097152
adb shell setprop debug.sqlite.lookaside "1200_120"
adb shell setprop debug.sqlite.wal.syncmode NORMAL
adb shell setprop debug.sqlite.journalsizelimit 1048576
adb shell setprop debug.sqlite.wal.truncatesize 1048576
adb shell setprop debug.sqlite.wal.poolsize 1048576
adb shell setprop debug.sqlite.wal.autocheckpoint 350
adb shell setprop debug.sqlite.busy_timeout 1250
adb shell setprop debug.sqlite.idle_connection_timeout 30000
adb shell setprop debug.sqlite.no_double_quoted_strs false
adb shell setprop debug.sqlite.close_idle_connections true
adb shell settings put --user 0 global sqlite_compatibility_wal_flags legacy_compatibility_wal_enabled=false,wal_syncmode=NORMAL,truncate_size=524288

adb shell settings put global ENFORCE_PROCESS_LIMIT false
adb shell settings put global MAX_SERVICE_INACTIVITY false
adb shell settings put global MIN_HIDDEN_APPS false
adb shell settings put global MAX_HIDDEN_APPS false
adb shell settings put global CONTENT_APP_IDLE_OFFSET false
adb shell settings put global EMPTY_APP_IDLE_OFFSET false
adb shell settings put global MAX_ACTIVITIES false
adb shell settings put global ACTIVITY_INACTIVE_RESET_TIME false
adb shell settings put global MAX_RECENT_TASKS false
adb shell settings put global MIN_RECENT_TASKS false
adb shell settings put global APP_SWITCH_DELAY_TIME false
adb shell settings put global MAX_PROCESSES false
adb shell settings put global PROC_START_TIMEOUT false
adb shell settings put global CPU_MIN_CHECK_DURATION false
adb shell settings put global GC_TIMEOUT false
adb shell settings put global SERVICE_TIMEOUT false
adb shell settings put global MIN_CRASH_INTERVAL false

adb shell settings put secure tap_duration_threshold 0.0
adb shell settings put secure touch_blocking_period 0.0

adb shell settings put system tube_amp_effect 0
adb shell settings put system k2hd_effect 0
adb shell settings put system call_noise_reduction 1
adb shell settings put system call_extra_volume 1
adb shell setprop debug.performance.accoustic.force true
adb shell setprop debug.stagefright.omx_default_rank.sw-audio 0

adb shell settings put global ble_scan_always_enabled 0


adb shell setprop debug.hwui.profile false
adb shell setprop debug.hwui.webview_overlays_enabled true
adb shell setprop debug.hwui.render_thread true
adb shell setprop debug.skia.max_memory_usage_mb 768
adb shell setprop debug.hwui.drop_shadow_cache_size 40
adb shell setprop debug.hwui.texture_cache_size 200
adb shell setprop debug.hwui.gradient_cache_size 32
adb shell setprop debug.hwui.path_cache_size 32
adb shell setprop debug.hwui.shape_cache_size 20
adb shell setprop debug.hwui.layer_cache_size 64
adb shell setprop debug.hwui.enable_f16 true
adb shell setprop debug.hwui.enable_partial_updates true
adb shell setprop debug.skia.threaded_mode true
adb shell setprop debug.hwui.render_thread_count 3
adb shell setprop debug.skia.num_render_threads 3
adb shell setprop debug.skia.render_thread_priority 1
adb shell settings put global enable_gpu_renderer true
adb shell setprop debug.hwui.target_cpu_time_percent 72
adb shell setprop debug.hwui.target_gpu_time_percent 40
adb shell setprop debug.enable_scissor_optimization true
adb shell setprop debug.hwui.disable_scissor_opt false
adb shell setprop debug.hwui.shadow.renderer monolithic
adb shell setprop debug.hwui.use_gpu_pixel_buffers true
adb shell setprop debug.hwui.render_dirty_regions true
adb shell setprop debug.hwui.show_dirty_regions false
adb shell settings put global DEBUG_DIRTY_REGION false
adb shell settings put global use_egl_mode 1
adb shell setprop debug.egl.buffcount 4
adb shell setprop debug.egl.swapinterval 1
adb shell setprop debug.egl.force_msaa false
adb shell setprop debug.egl.force_fxaa false
adb shell setprop debug.egl.force_smaa false
adb shell setprop debug.egl.force_ssaa false
adb shell setprop debug.egl.force_taa false
adb shell setprop debug.egl.force_txaa false
adb shell setprop debug.egl.force_csaa false
adb shell setprop debug.egl.msaa 0
adb shell setprop debug.hwui.msaa_sample_count 1
adb shell setprop debug.vulkan.enable_msaa false
adb shell setprop debug.hwui.disable_msaa true
adb shell setprop debug.sf.disable_antialiasing 1
adb shell setprop debug.gl.swapinterval 1
adb shell setprop debug.enable.sglscale 1
adb shell setprop debug.gr.swapinterval 1
adb shell setprop debug.gr.numframebuffers 3
adb shell setprop debug.composition.type asn
adb shell setprop debug.hwc.composition.type asn
adb shell setprop debug.mediatek.composition.type asn
adb shell setprop debug.gralloc.gfx_ubwc_disable 0
adb shell setprop debug.gralloc.enable_fb_ubwc 1
adb shell setprop debug.hwui.skip_empty_damage true
adb shell setprop debug.hwui.use_buffer_age true
adb shell setprop debug.hwui.use_partial_updates true
adb shell setprop debug.hwui.use_hint_manager true
adb shell setprop debug.hwui.clip_surfaceviews false
adb shell setprop debug.hwui.disable_draw_defer false
adb shell setprop debug.hwui.disable_draw_reorder false
adb shell setprop debug.hwui.app_memory_policy true
adb shell setprop debug.hwui.filter_test_overhead false
adb shell settings put global texture_atlas_cache_override 0.30
adb shell settings put global texture_atlas_cache_entry_override 0.04
adb shell settings put global texture_atlas_map_pool_override 0.18
adb shell settings put global buffer_size 1.0
adb shell setprop debug.hwui.disable_zrle 0
adb shell setprop debug.sf.enable 1
adb shell setprop debug.sf.layer_smoothness 5
adb shell setprop debug.sf.layer_timeout 50
adb shell setprop debug.sf.early_phase_limit 3
adb shell setprop debug.sf.viewmotion 0
adb shell setprop debug.sf.swapinterval 1
adb shell setprop debug.sf.enable_egl_backpressure 1
adb shell setprop debug.sf.enable_hgl 1
adb shell setprop debug.sf.max_igbp_list_size 0
adb shell setprop debug.sf.max_igbp_buffers 0
adb shell setprop debug.sf.sa_enable 1
adb shell setprop debug.sf.lag_adj 0
adb shell setprop debug.sf.showupdates 0
adb shell setprop debug.sf.showcpu 0
adb shell setprop debug.sf.showbackground 0
adb shell setprop debug.sf.showfps 0
adb shell setprop debug.sf.showentropy 0
adb shell setprop debug.sf.showgpu 0
adb shell setprop debug.sf.showopengl 0
adb shell setprop debug.sf.showram 0
adb shell setprop debug.sf.showswap 0
adb shell setprop debug.sf.showthermal 0
adb shell setprop debug.sf.showvulkan 0
adb shell setprop debug.sf.showzram 0
adb shell setprop debug.sf.showtouchscreen 0
adb shell setprop debug.sf.gpu_comp_tiling 1
adb shell setprop debug.sf.recomputecrop 0
adb shell setprop debug.sf.gpu_freq_index 4
adb shell setprop debug.sf.hwc.canUseABC 1
adb shell setprop debug.sf.enable_small_dirty_detection true
adb shell setprop debug.sf.send_late_power_session_hint true
adb shell setprop debug.sf.send_early_power_session_hint true
adb shell setprop debug.surface_flinger.protected_contents false
adb shell setprop debug.sf.enable_layer_caching true
adb shell setprop debug.sf.enable_gl_backpressure 1
adb shell setprop debug.sf.perf_fps_early_gl_phase_offset_ns 10000000
adb shell setprop debug.surface_flinger.vsync_event_phase_offset_ns 3000000
adb shell setprop debug.surface_flinger.vsync_sf_event_phase_offset_ns 3000000
adb shell setprop debug.sf.early_app_phase_offset_ns 500000
adb shell setprop debug.sf.early_gl_app_phase_offset_ns 15000000
adb shell setprop debug.sf.early_gl_phase_offset_ns 3000000
adb shell setprop debug.sf.early_phase_offset_ns 500000
adb shell setprop debug.sf.high_fps_early_gl_phase_offset_ns 6500000
adb shell setprop debug.sf.high_fps_early_phase_offset_ns 6100000
adb shell setprop debug.sf.high_fps_late_app_phase_offset_ns 1000000
adb shell setprop debug.sf.phase_offset_threshold_for_next_vsync_ns 12100000
adb shell setprop debug.sf.early.app.duration 16666666
adb shell setprop debug.sf.early.sf.duration 16666666
adb shell setprop debug.sf.earlyGl.app.duration 16666666
adb shell setprop debug.sf.earlyGl.sf.duration 16666666
adb shell setprop debug.sf.late.app.duration 33333333
adb shell setprop debug.sf.late.sf.duration 33333333
adb shell setprop debug.sf.hwc.min.duration 25000000
adb shell setprop debug.sf.region_sampling_timer_timeout_ns 200000000
adb shell setprop debug.sf.region_sampling_period_ns 200000000
adb shell setprop debug.renderengine.frame_interval_ns 8333333
adb shell setprop debug.hwui.frame_time_budget_ns 8333333
adb shell setprop debug.sf.disable_backpressure 0
adb shell setprop debug.sf.enable_advanced_sf_phase_offset 1
adb shell setprop debug.sf.use_phase_offsets_as_durations 1
adb shell setprop debug.sf.disable_client_composition_cache 0
adb shell setprop debug.sf.treat_170m_as_sRGB 0
adb shell setprop debug.sf.latch_unsignaled 0
adb shell setprop debug.sf.auto_latch_unsignaled true
adb shell setprop debug.sf.enable_planner_prediction true
adb shell setprop debug.sf.hwc_hotplug_error_via_neg_vsync 0
adb shell setprop debug.sf.hwc_hdcp_via_neg_vsync 0
adb shell setprop debug.sf.layer_caching_active_layer_timeout_ms 1000
adb shell setprop debug.sf.predict_hwc_composition_strategy 0
adb shell device_config put surface_flinger_native_boot max_frame_buffer_acquired_buffers 3
adb shell settings put global Partial_split 0
adb shell setprop debug.hwui.enable_bp_cache true
adb shell settings put global running_without_sync_framework false
adb shell settings put global present_time_offset_from_vsync_ns 0
adb shell setprop debug.rs.max-threads 3
adb shell setprop debug.hwui.force_flush_of_tiles 0
adb shell setprop debug.hwui.force_gpu_filter_bicubic 0
adb shell setprop debug.hwui.render_priority 1
adb shell setprop debug.hwui.use_renderscript 0
adb shell setprop debug.mdpcomp.maxpermixer 4
adb shell setprop debug.mdpcomp.maxlayer 3
adb shell setprop debug.egl.native_scaling true
adb shell setprop debug.hwui.render_dirty_region_size 1
adb shell setprop debug.hwui.composition 1
adb shell setprop debug.hwui.force_gpu_render 0
adb shell setprop debug.oculus.gpuLevel 2
adb shell setprop debug.OVRManager.gpuLevel 2
adb shell setprop debug.mdp.ctl.enable_a_llcc true
adb shell setprop debug.enable-force-gpu-rendering false
adb shell setprop debug.disable.hwacc 0
adb shell setprop debug.mediatek.appgamepq_compress 1
adb shell setprop debug.mediatek.disp_decompress 0
adb shell setprop debug.disable_client_composition_cache 0
adb shell setprop debug.forceAutoTextureCompression 1
adb shell setprop debug.hwc.dynThreshold 3.5
adb shell setprop debug.hwc.dynThresholdYuv 2.0
adb shell setprop debug.gles.layers EGL_KHR_gl_texture_cubemap_image,EGL_KHR_gl_texture_3D_image,EGL_KHR_gl_renderbuffer_image
adb shell setprop debug.hwc.swapchain 1
adb shell setprop debug.hwc.debug_composition_cache 0
adb shell setprop debug.hwui.disable_gpu_cache false
adb shell setprop debug.gralloc.map_fb_memory 1
adb shell setprop debug.hal_client_domain default
adb shell setprop debug.hwc.bq_count 3
adb shell setprop debug.hwc.compose_level 0
adb shell setprop debug.hwui.force_gpu_for_2d 0
adb shell setprop debug.hwc.disabletonemapping false
adb shell setprop debug.hwc.mdpThreshold 5.0
adb shell setprop debug.hwui.renderscript 0
adb shell setprop debug.hwui.force_cpu_layers 0
adb shell setprop debug.hwui.use_small_cache 0
adb shell setprop debug.hwc.nodirtyregion 0
adb shell setprop debug.hwc.force_gpu 0
adb shell setprop debug.hwui.use_d2d 1
adb shell setprop debug.hwc.winupdate 1
adb shell setprop debug.hwui.use_d2d_for_layer_draws 1
adb shell setprop debug.hwui.use_gl_surface_for_screenshots 0
adb shell setprop debug.mdpcomp.4k2kSplit 1
adb shell setprop debug.qsg_renderer qsggl
adb shell setprop debug.renderer.process 1
adb shell setprop debug.renderer.process_compound 1
adb shell setprop debug.renderthread.reduceopstasksplitting true
adb shell setprop debug.rs.default-CPU-buffer 32768
adb shell setprop debug.rs.forcecompat 0
adb shell setprop debug.scenegraph.batching_performance 1
adb shell setprop debug.sdm.support_writeback 1
adb shell setprop debug.gpu.texture_cache_size 2048
adb shell settings put global render_shadows_in_compositor true
adb shell settings put global hardware_accelerated_rendering_enabled 1
adb shell settings put global gpu_renderer 1
adb shell settings put global gpu_texture_cache_size 4096
adb shell settings put global hardware_accelerated_graphics_decoding 1
adb shell settings put global gpu_mode 1
adb shell setprop debug.fps.divisor 1
adb shell setprop debug.hwui.renderer.batch true
adb shell setprop debug.renderengine.present_thread_priority normal
adb shell setprop debug.hwui.renderer_mode graphite
adb shell settings put global anim_frame_skip 0
adb shell settings put global launcher_transition_skip 0
adb shell settings put system wallpaper_display_optimization 1
adb shell settings put global enable_render_thread_opt 1
adb shell settings put global enable_render_cache_priority 1
adb shell settings put global disable_ui_block_watchdog 1
adb shell settings put global pre_render_pipeline_optimization 1
adb shell settings put global enable_sysui_prewarm_cache 1
adb shell settings put global hardware_draw_thread_priority_boost 1
adb shell settings put global render_frame_batch_optimize 1
adb shell settings put global ui_draw_batch_priority_boost 1
adb shell setprop debug.gralloc.disable_ahardware_buffer 0
adb shell setprop debug.ui.default_mapper 4
adb shell setprop debug.ui.default_gralloc 4
adb shell setprop debug.renderengine.graphite true
adb shell setprop debug.hwui.shadow_renderer graphite
adb shell setprop debug.hwui.drawing_enabled true
adb shell setprop debug.threadedOpt 1
adb shell setprop debug.sf.set_binder_thread_rt 1
adb shell setprop debug.sf.multithreaded_present 1
adb shell setprop debug.hwui.render_ahead false
adb shell setprop debug.gfx.driver 1
adb shell setprop debug.skia.enable_reuse_scratch_textures 1
adb shell setprop debug.renderengine.blur_algorithm true
adb shell setprop debug.renderengine.capture_filename ''
adb shell setprop debug.renderengine.restore_blur_step true
adb shell setprop debug.renderengine.graphite_preview_optin true
adb shell setprop debug.sf.hwc_service_name drmfb
adb shell setprop debug.sf.enable_hwc_vds 0
adb shell setprop debug.sf.present_time_offset_ns 0
adb shell setprop debug.hwui.anim_pipeline adaptive
adb shell setprop debug.sf.draw_policy adaptive
adb shell setprop debug.sf.pipeline_composition_mode adaptive
adb shell setprop debug.gpu.composition_optimization_mode adaptive
adb shell setprop debug.hwui.render_throttle 0
adb shell setprop debug.sf.flush_behavior_immediate 0
adb shell settings put global enable_app_draw_immediate 0
adb shell settings put global wallpaper_display_optimization 1
adb shell settings put global wallpaper_render_priority 0
adb shell settings put global compositor_jank_ignore true
adb shell settings put global render_engine_retries 0
adb shell settings put global vsync_skew_control 0
adb shell settings put global display_vsync_smoothness_boost 0
adb shell settings put global dynamic_render_task_control 1
adb shell settings put global dynamic_thread_priority_control 1
adb shell settings put global fast_jank_recovery 0
adb shell settings put global enforce_render_path_consistency 0
adb shell settings put global frame_jank_detector_disable 1
adb shell settings put global render_pipeline_injection_override 0
adb shell settings put global frame_buffer_flush_disable 1
adb shell settings put global frame_dispatch_engine_mode shared
adb shell settings put global render_queue_policy adaptive
adb shell settings put global gpu_thread_frame_persist 0
adb shell settings put global ui_surface_render_frame_push 0
adb shell settings put global surfaceflinger_composition_mode overlay
adb shell settings put global frame_rate_protection_disable 0
adb shell settings put global animation_frame_hold_force 0
adb shell settings put global hwui_frame_defer_disable 0
adb shell settings put global buffer_hold_full_render 0
adb shell settings put global render_thread_draw_queue_extend 0
adb shell settings put global input_frame_sync_resolution normal
adb shell settings put global system_frame_policy_persisted 0
adb shell settings put global hardware_accelerated true

adb shell setprop debug.surface_flinger.enable_sdr_dimming 1
adb shell setprop debug.display.cabc.level 3
adb shell setprop debug.hwui.disabledither true
adb shell setprop debug.hwc.force_gpu_reset_on_hotplug false
adb shell setprop debug.hwc.force_gpu_reset_on_change false
adb shell setprop debug.hwc.force_gpu_reset_on_vsync false
adb shell setprop debug.sf.enable_adpf_cpu_hint true

adb shell setprop debug.doze.component 0

adb shell setprop debug.surface_flinger.enable_frame_rate_override 120
adb shell setprop debug.hwui.frame_rate 120
adb shell setprop debug.fps.max 120
adb shell setprop debug.OVRPlugin.systemDisplayFrequency 120
adb shell setprop debug.display.peak_refresh_rate 120
adb shell setprop debug.sf.fps 120
adb shell setprop debug.sf.scroll_boost_refreshrate 120
adb shell setprop debug.hwui.fps 120
adb shell setprop debug.refresh_rate.view_override 120.0
adb shell setprop debug.frame.pacing 120.0
adb shell setprop debug.hwc.max_fps 120
adb shell setprop debug.javafx.animation.frame 120.0
adb shell setprop debug.sf.max_frame_rate 120
adb shell setprop debug.javafx.animation.framerate 120.0
adb shell setprop debug.oculus.refreshRate 120.0
adb shell setprop debug.redroid.fps 120.0
adb shell setprop debug.sf.frame_rate_multiple_threshold 90
adb shell settings put global max_refresh_rate 120.0
adb shell settings put global user_refresh_rate 120.0
adb shell settings put global peak_refresh_rate 120.0
adb shell settings put global max_frame_rate 120
adb shell settings put global default_refresh_rate 120
adb shell settings put global adaptive_refresh_rate 120
adb shell setprop debug.hwui.fps_divisor 1
adb shell setprop debug.sf.use_frame_rate_priority 1
adb shell settings put system surface_flinger_use_frame_rate_api true
adb shell setprop debug.display.render_frame_rate_is_physical_refresh_rate true
adb shell setprop debug.sf.set_idle_timer_ms 1000
adb shell setprop debug.composition.sync_mode 0
adb shell setprop debug.hwui.fb_size_percent 100
adb shell setprop debug.hwui.dyn_fps 1
adb shell setprop debug.sf_frame_rate_multiple_fences 0
adb shell setprop debug.surface_flinger.refresh_rate_switching 1
adb shell setprop debug.hwui.frame_time_limit 8
adb shell setprop debug.javafx.animation.fullspeed true
adb shell setprop debug.performance.force_fps 0
adb shell setprop debug.sf.min-frame_rate_multiple_threshold 1
adb shell setprop debug.renderengine.vsync_enforce_mode relaxed
adb shell setprop debug.fps.governor relaxed
adb shell setprop debug.hwc.asyncdisetprop 0
adb shell setprop debug.sf.vsync.native 1
adb shell setprop debug.hwc.fakevsync 0
adb shell setprop debug.sf.recompute_visible_regions 0
adb shell setprop debug.sf.enable_advanced_dithering 1
adb shell setprop debug.sf.predict_composition_strategy 0
adb shell setprop debug.hwui.jank_threshold 100
adb shell setprop debug.hwui.enable_buffer_queue_pacing 1
adb shell settings put global default_fps_override 0
adb shell settings put global enable_frame_pacing false
adb shell settings put global disable_vsync_fallback true
adb shell settings put global max_render_ahead_frames 0
adb shell settings put global refresh_rate_switching_type 1
adb shell settings put global frame_drop_guard 0
adb shell settings put global display_render_ahead_limit 0
adb shell settings put global draw_pipeline_resync_frame 1
adb shell settings put global ui_scroll_frame_queue_optimize 1
adb shell settings put global scroll_rasterizer_latency_optimize 1
adb shell settings put global frame_render_smoothness_enhancer 0
adb shell settings put global vsync_phase_adjust 0
adb shell settings put global frame_buffer_drop_fix 0
adb shell settings put global enable_global_frame_scheduler 0
adb shell settings put global enforce_frame_coherence 0
adb shell settings put global ui_render_skip_limit 0
adb shell settings put global bypass_framerate_scaling 0
adb shell settings put global stable_framerate_mode 0

adb shell setprop debug.config.media.video.ais.support true
adb shell setprop debug.config.media.video.frc.support true
adb shell setprop debug.media.video.frc true
adb shell setprop debug.media.video.vpp false
adb shell setprop debug.stagefright.ccodec 4
adb shell setprop debug.stagefright.omx_default_rank 256
adb shell setprop debug.media.codec2 2
adb shell setprop debug.stagefright.c2inputsurface -1
adb shell settings put global hardware_accelerated_video_decode 1
adb shell settings put global hardware_accelerated_video_encode 1

adb shell settings put global scrollingcache 1
adb shell setprop debug.qctwa.preservebuf 1
adb shell settings put global app_standby_enabled 1
adb shell setprop debug.kill_allocating_task 0
adb shell settings put global always_finish_activities 0
adb shell settings put global force_background_check false
adb shell settings put global forced_app_standby_for_small_battery_enabled true

adb shell settings put global zram 0
adb shell settings put global zram_enabled 0
adb shell settings put global ram_expand_size 0
adb shell settings put global usap_prefer_idle true
adb shell settings put global usap_priority_boost false
adb shell settings put global usap_aggressive_refill false
adb shell settings put global usap_refill_threshold 0
adb shell settings put global usap_pool_refill_delay_ms 500
adb shell settings put global usap_pool_size_min 2
adb shell settings put global usap_pool_size_max 4
adb shell device_config put activity_manager use_compaction true
adb shell settings put global settings_enable_monitor_phantom_procs true
adb shell device_config put activity_manager max_phantom_processes 64
adb shell settings put global boot_time_max_phantom_processes 64
adb shell device_config put activity_manager use_oom_re_ranking true
adb shell device_config put activity_manager proactive_kills_enabled false
adb shell device_config put runtime_native_boot enable_generational_cc true
adb shell device_config put runtime_native_boot is_uffd_gc_enabled true
adb shell settings put global enable_uffd_gc_2 true
adb shell settings put global offload_queue_enabled true
adb shell device_config put runtime_native_boot enable_readahead true
adb shell settings put global iorap_readahead_enable true
adb shell setprop debug.c2.use_dmabufheaps 1
adb shell setprop debug.ioprio 5
adb shell settings put global native_heap_zero_init 0
adb shell settings put global native_memtag_sync 0
adb shell settings put global cgroup_disable memory

adb shell settings put global activity_starts_logging_enabled 0
adb shell setprop debug.atrace.tags.enableflags false
adb shell settings put secure send_action_app_error 0
adb shell settings put system send_security_reports 0
adb shell setprop debug.logcat.enable false
adb shell setprop debug.generate-debug-info false
adb shell setprop debug.sf.log_expensive_rendering 0
adb shell setprop debug.overlayui.enable 0
adb shell setprop debug.egl.prifiler 0
adb shell setprop debug.systemui.latency_tracking 0
adb shell setprop debug.qsg.renderer 0
adb shell setprop debug.renderengine.capture_skia_ms 0
adb shell setprop debug.hwui.initialize_gl_always true
adb shell setprop debug.hwui.skip_eglmanager_telemetry true
adb shell setprop debug.hwui.profile.maxframes 0
adb shell setprop debug.hwui.skp_filename false
adb shell setprop debug.hwui.show_non_rect_clip hide
adb shell setprop debug.hwui.skia_use_perfetto_track_events false
adb shell setprop debug.hwui.skia_tracing_enabled false
adb shell setprop debug.hwui.capture_skp_enabled false
adb shell setprop debug.hwui.trace_gpu_resources false
adb shell setprop debug.hwui.show_layers_updates false
adb shell setprop debug.hwui.level 0
adb shell setprop debug.hwui.skia_atrace_enabled 0
adb shell setprop debug.hwc.otf 0
adb shell setprop debug.mdpcomp.logs 0
adb shell setprop debug.gpu.debug_layers_on 0
adb shell setprop debug.egl.profiler 0
adb shell setprop debug.hwc_dump_en 0
adb shell setprop debug.sf.dump 0
adb shell setprop debug.sf.ddms 0
adb shell setprop debug.sf.gpuoverlay 0
adb shell setprop debug.sf.sa_log 0
adb shell setprop debug.sf.enable_transaction_tracing false
adb shell setprop debug.sf.nativedump false
adb shell setprop debug.gpu.mode 0
adb shell setprop debug.hwui.use_dvfs 0
adb shell setprop debug.rs.debug 0
adb shell setprop debug.rs.rsov 0
adb shell setprop debug.rs.profile 0
adb shell setprop debug.rs.script 0
adb shell setprop debug.rs.shader 0
adb shell setprop debug.rs.shader.attributes 0
adb shell setprop debug.rs.shader.uniforms 0
adb shell setprop debug.rs.visual 0
adb shell setprop debug.rs.reduce 0
adb shell setprop debug.rs.reduce-split-accum 0
adb shell setprop debug.egl.log_config 0
adb shell setprop debug.sf.enable_egl_image_tracker 0
adb shell setprop debug.show_refresh_rate_overlay_spinner 0
adb shell setprop debug.egl.callstack 0
adb shell setprop debug.choreographer.callback 0
adb shell setprop debug.disable_FragmentIndex true
adb shell setprop debug.egl.traceGpuCompletion 0
adb shell setprop debug.hwc.showfps 0
adb shell setprop debug.hwc.debug_level 0
adb shell setprop debug.hwc.debug_view 0
adb shell setprop debug.hwc.debug_overlay 0
adb shell setprop debug.hwui.capture_skp_frames 0
adb shell setprop debug.hwui.layer 0
adb shell setprop debug.hwui.layer_stats 0
adb shell setprop debug.hwui.show_fps 0
adb shell setprop debug.hwui.show_phases 0
adb shell setprop debug.hwui.show_timings 0
adb shell setprop debug.hwui.profiler 0
adb shell setprop debug.hwui.show_draw_order 0
adb shell setprop debug.hwui.show_perfetto 0
adb shell setprop debug.hwui.show_draw_calls 0
adb shell setprop debug.hwui.perfetto_profile_mode none
adb shell setprop debug.hwui.show_render_thread_time 0
adb shell setprop debug.hwui.show_layer_grid 0
adb shell setprop debug.hwui.show_layer_bounds 0
adb shell setprop debug.hwui.overdraw false
adb shell setprop debug.hwui.trace 0
adb shell setprop debug.hwui.force_gpu_for_layer_tests 0
adb shell setprop debug.perfhudes 1
adb shell setprop debug.hwui.use_gl_trace 0
adb shell settings put global gpu_debug_layers 0
adb shell setprop debug.hwc.logvsync 0
adb shell settings put global assist_launch_event_logging_enabled 0
adb shell settings put global frame_skip_debug 0
adb shell settings put global interaction_jank_monitor_enabled false
adb shell settings put global interaction_jank_monitor_debug_overlay_enabled false
adb shell setprop debug.performance_schema_max_memory_classes 0
adb shell settings put system rakuten_denwa 0
adb shell settings put global debug_test 0
adb shell settings put global netstats_store_files_in_apexdata false
adb shell settings put global netstats_import_legacy_target_attempts 0
adb shell setprop debug.qualcomm.sns.hal 0
adb shell setprop debug.qualcomm.sns.daemon 0
adb shell setprop debug.qualcomm.sns.libsensor1 0
adb shell setprop debug.enable.wl_log 0
adb shell settings put global netstats_enabled 0
adb shell device_config put runtime_native_boot disable_lock_profiling true
adb shell device_config put latency_tracker enabled false
adb shell device_config put runtime_native_boot enable_perfetto false
adb shell settings put global kernel_cpu_thread_reader_num_buckets 0
adb shell settings put global disable_lock_profiling true
adb shell settings put global disable_app_profiler_pss_profiling true
adb shell settings put global log_history_size 0
adb shell settings put global max_buffer_size 0
adb shell settings put global app_usage_enabled 0
adb shell settings put global package_usage_stats_enabled 0
adb shell settings put global recent_usage_data_enabled 0
adb shell settings put global memory_usage_profiling_enabled 0
adb shell settings put global max_logcat_lines 0
adb shell settings put global logger_buffer_size 0
adb shell settings put system force_enable_pss_profiling 0
adb shell settings put global google_report_safetynet_status 0
adb shell settings put global upload_log_perf_metrics 0
adb shell settings put global storage_manager_active_duration 0
adb shell setprop debug.MB.running 0
adb shell setprop debug.MB.inner.running 0
adb shell setprop debug.level 0
adb shell setprop debug.performance false
adb shell setprop debug.assert 0
adb shell setprop debug.atrace.app_number 0
adb shell setprop debug.choreographer.skipwarning 100
adb shell setprop debug.hang.count 0
adb shell setprop debug.onetrace.native.tag 0
adb shell setprop debug.onetrace.tag 0
adb shell setprop debug.onetrace.version 0
adb shell setprop debug.performance.profile 0
adb shell setprop debug.lldb-rpc-server 0
adb shell setprop debug.mdlogger.Running 0
adb shell setprop debug.mono.log none
adb shell setprop debug.performance_schema 0
adb shell setprop debug.profiler.target_performance_percent 0
adb shell setprop debug.tracing.screen_state 0
adb shell setprop debug.vendor.nhmonitor.delay30dump true
adb shell setprop debug.vendor.nhmonitor.status false
adb shell setprop debug.wave.perfmonitor.mode 0
adb shell setprop debug.tracing.battery_status 0
adb shell cmd looper_stats disable
adb shell settings put global looper_stats enabled false
adb shell settings put global log_mp4dectime 0
adb shell settings put global log_posttime 0
adb shell settings put global log_profile 0
adb shell settings put global log_playerdriver 0
adb shell settings put global log_metadatadriver 0
adb shell settings put global log_playerengine 0
adb shell settings put global log_datapath 0
adb shell settings put global log_mp4parsernode 0
adb shell settings put global log_basedecnode 0
adb shell settings put global log_audiodecnode 0
adb shell settings put global log_videodecnode 0
adb shell settings put global log_outputnode 0
adb shell settings put global log_outputnodeinputport 0
adb shell settings put global log_audiooutput 0
adb shell settings put global log_surfaceoutput 0
adb shell settings put global log_omxmp4 0
adb shell settings put global log_ao 0
adb shell settings put global log_fps_interval 0
adb shell settings put global log_frame_info 0
adb shell setprop db.log.slow_query_threshold 0
adb shell setprop db.log.detailed 0
adb shell setprop log.tag.SQLiteLog SUPPRESS
adb shell setprop log.tag.SQLiteStatements SUPPRESS
adb shell setprop log.tag.SQLiteTime SUPPRESS
adb shell setprop log.tag.stats_log OFF

adb shell setprop debug.systemuicompilerfilter everything
adb shell settings put global enable_app_launch_jit_mode 1
adb shell settings put global disable_compact_dex true
adb shell setprop debug.usejit true



adb shell settings put global storage_benchmark_interval 604800000
adb shell settings put global fstrim_mandatory_interval 2592000000
adb shell settings put global sys_storage_cache_max_bytes 524288000
adb shell settings put global sys_storage_cache_percentage 10
adb shell setprop debug.ums.hardware true

adb shell settings put global network_recommendations_enabled 0
adb shell settings put global network_scoring_ui_enabled 0
adb shell settings put global tether_offload_disabled 0
adb shell settings put global wifi_power_save 1
adb shell settings put global mobile_data_always_on 0
adb shell settings put global default_restrict_background_data 1
adb shell settings put secure adaptive_connectivity_enabled 1
adb shell settings put global enable_cellular_on_boot 1
adb shell settings put system wifi_assistant 1
adb shell settings put global connectivity_metrics_buffer_size 0
adb shell cmd connectivity set-chain3-enabled false
adb shell settings put global wifi_coverage_extend_feature_enabled 0
adb shell settings put global wifi_suspend_optimizations_enabled 1
adb shell settings put global udp_rmem_min 65536
adb shell settings put global udp_wmem_min 65536
adb shell settings put system cloud_dns_happy_eyeballs_priority_enabled 1
adb shell settings put global wifi_scan_always_enabled 0
adb shell setprop debug.performance_schema_max_socket_classes 0
adb shell settings put global captive_portal_mode 1
adb shell settings put global captive_portal_detection_enabled 1
adb shell settings put global adaptive_connectivity_enabled 1
adb shell settings put global network_avoid_bad_wifi 1
adb shell settings put global network_prediction_enabled 0
adb shell settings put global wifi_scan_throttle_enabled 1
adb shell settings put global wifi_poor_connection_warning 1
adb shell settings put global wifi_wakeup_enabled 0
adb shell settings put global force-hi-perf-mode 0
adb shell settings put global set-ipreach-disconnect 0
adb shell settings put global set-multipath-preference true
adb shell settings put global set-default-network-active true
adb shell settings put global set-emergency-call-state 0
adb shell settings put global set-emergency-callback-mode 0
adb shell settings put global force-softap-band 0
adb shell settings put system wifi_channel_utilization 0
adb shell settings put global wifi_selectable_zone_enable 1
adb shell settings put global wifi_boost_5g 1
adb shell settings put global wifi_verbose_logging_enabled 0
adb shell settings put global wifi_safe_mode 0
adb shell settings put global wifi_dynamic_bw_switch 1
adb shell settings put global subscription_mode 0
adb shell settings put global wifi_region JP

