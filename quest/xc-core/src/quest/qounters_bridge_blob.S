// Embeds libxc-qounters.so (the Qounters++ bridge) into libxc-core.so. The path comes from
// CMake (XC_QOUNTERS_BRIDGE_SO); qounters_integration.cpp unpacks and loads it on demand.
    .section .rodata.xc_qounters_bridge, "a", %progbits
    .balign 16
    .global xc_qounters_bridge_begin
    .hidden xc_qounters_bridge_begin
    .type xc_qounters_bridge_begin, %object
xc_qounters_bridge_begin:
    .incbin XC_QOUNTERS_BRIDGE_SO_PATH
    .global xc_qounters_bridge_end
    .hidden xc_qounters_bridge_end
    .type xc_qounters_bridge_end, %object
xc_qounters_bridge_end:
    .byte 0
    .section .note.GNU-stack, "", %progbits
