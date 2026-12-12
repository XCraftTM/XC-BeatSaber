#pragma once

// Cross-version Beat Saber Quest compatibility layer:
//   - 1.40.8: beatsaber-hook 6.4.2 (beatsaber-hook/shared/utils/*, SafePtrUnity<T>, il2cpp_utils)
//   - 1.45.3: beatsaber-hook 9.4.3 (beatsaber-hook/shared/*, i2c namespace, safe_ptr<T*, U>)

#ifdef XC_BS_1_45_3

#include <cstddef>
#include <optional>
#include <type_traits>

#include "beatsaber-hook/shared/api.hpp"
#include "beatsaber-hook/shared/arrayw.hpp"
#include "beatsaber-hook/shared/byref.hpp"
#include "beatsaber-hook/shared/find.hpp"
#include "beatsaber-hook/shared/hooking.hpp"
#include "beatsaber-hook/shared/listw.hpp"
#include "beatsaber-hook/shared/members.hpp"
#include "beatsaber-hook/shared/safeptr.hpp"
#include "beatsaber-hook/shared/stringw.hpp"
#include "beatsaber-hook/shared/types.hpp"
#include "beatsaber-hook/shared/utils.hpp"

// Bridge SafePtr<T> and SafePtrUnity<T> (taking non-pointer T) onto beatsaber-hook 9's safe_ptr<T*, U>.
template <typename T, bool IsUnity>
struct XcSafePtrCompat : public safe_ptr<T*, IsUnity> {
    using Base = safe_ptr<T*, IsUnity>;
    using Base::Base;

    XcSafePtrCompat() = default;
    XcSafePtrCompat(std::nullptr_t) noexcept {}
    XcSafePtrCompat(T* p) {
        if (p) Base::emplace(p);
    }
    XcSafePtrCompat(XcSafePtrCompat const&) = default;
    XcSafePtrCompat(XcSafePtrCompat&&) = default;
    XcSafePtrCompat& operator=(XcSafePtrCompat const&) = default;
    XcSafePtrCompat& operator=(XcSafePtrCompat&&) = default;

    XcSafePtrCompat& operator=(T* p) {
        emplace(p);
        return *this;
    }
    XcSafePtrCompat& operator=(std::nullptr_t) {
        Base::clear();
        return *this;
    }

    inline void emplace(T* p) {
        if (!p) {
            Base::clear();
        } else {
            Base::emplace(p);
        }
    }

    inline bool isAlive() const noexcept { return static_cast<bool>(*this); }
    inline bool isHandleValid() const noexcept { return Base::unchecked_ptr() != nullptr; }
    inline T* ptr() const noexcept { return Base::unchecked_ptr(); }
    inline T* operator->() const noexcept { return Base::unchecked_ptr(); }
};

template <typename T>
using SafePtr = XcSafePtrCompat<T, false>;

template <typename T>
using SafePtrUnity = XcSafePtrCompat<T, true>;

template <typename T>
using ByRef = ::by_ref<T>;

#ifndef byref
#define byref(x) ::by_ref(x)
#endif

inline Il2CppString* toIl2CppString(const ::StringW& s) noexcept {
    return reinterpret_cast<Il2CppString*>(s.convert());
}

#ifndef classof
#define classof(T) ::i2c::class_of<T>()
#endif
#ifndef csTypeOf
#define csTypeOf(T) ::i2c::cs_type_of<T>()
#endif

namespace il2cpp_utils {

template <typename T, typename U>
inline std::optional<T*> try_cast(U* obj) noexcept {
    if (!obj) return std::nullopt;
    T* res = ::i2c::try_cast<T*>(obj);
    if (!res) return std::nullopt;
    return res;
}

namespace il2cpp_type_check {

template <auto Method>
struct MetadataGetter {
    static inline auto methodInfo() { return ::i2c::metadata_getter<Method>::method_info(); }
};

template <typename T>
struct il2cpp_no_arg_class {
    static inline Il2CppClass* get() { return ::i2c::class_of<T>(); }
};

}  // namespace il2cpp_type_check
}  // namespace il2cpp_utils

namespace il2cpp_functions {

inline void Init() noexcept { ::i2c::functions::initialize(); }

inline void Class_Init(Il2CppClass* klass) {
    ::i2c::functions::initialize();
    if (klass) ::i2c::functions::Class_Init(klass);
}

inline Il2CppObject* object_new(Il2CppClass const* klass) {
    ::i2c::functions::initialize();
    return ::i2c::functions::object_new(klass);
}

}  // namespace il2cpp_functions

#else  // Beat Saber 1.40.8 (beatsaber-hook 6.4.2)

#include "beatsaber-hook/shared/utils/hooking.hpp"
#include "beatsaber-hook/shared/utils/il2cpp-functions.hpp"
#include "beatsaber-hook/shared/utils/il2cpp-utils-classes.hpp"
#include "beatsaber-hook/shared/utils/il2cpp-utils.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"

inline Il2CppString* toIl2CppString(const ::StringW& s) noexcept {
    return static_cast<Il2CppString*>(s);
}

#endif
