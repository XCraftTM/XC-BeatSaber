#pragma once

#if defined(__GNUC__) || defined(__clang__)
    #define XC_CORE_API __attribute__((visibility("default")))
#else
    #define XC_CORE_API
#endif
