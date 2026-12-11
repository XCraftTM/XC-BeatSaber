#pragma once

#include <string>
#include <utility>

namespace xc::protocol {

struct Status {
    bool ok = true;
    std::string error;

    static Status Ok() noexcept { return Status{true, {}}; }

    static Status Error(std::string message) { return Status{false, std::move(message)}; }

    explicit operator bool() const noexcept { return ok; }
};

template <typename T>
struct Result {
    bool ok = false;
    T value{};
    std::string error;

    static Result Ok(T val) { return Result{true, std::move(val), {}}; }

    static Result Error(std::string message) { return Result{false, T{}, std::move(message)}; }

    explicit operator bool() const noexcept { return ok; }
};

}  // namespace xc::protocol
