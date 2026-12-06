#include "smz_pdf.h"

#include <qpdf/Buffer.hh>
#include <qpdf/QPDF.hh>
#include <qpdf/QPDFExc.hh>
#include <qpdf/QPDFObjectHandle.hh>
#include <qpdf/QPDFPageDocumentHelper.hh>
#include <qpdf/QPDFPageObjectHelper.hh>
#include <qpdf/QPDFWriter.hh>

#include <cmath>
#include <cstdlib>
#include <cstring>
#include <functional>
#include <map>
#include <memory>
#include <set>
#include <string>
#include <vector>

namespace {
struct Image {
    QPDFObjectHandle stream;
    QPDFObjectHandle smask;
    smz_pdf_image_info info{};
};

void copy_error(const std::string &message, char *error, size_t length) {
    if (error && length > 0) {
        std::strncpy(error, message.c_str(), length - 1);
        error[length - 1] = '\0';
    }
}

struct Matrix {
    double a = 1, b = 0, c = 0, d = 1, e = 0, f = 0;
    Matrix concat(const Matrix &m) const {
        return Matrix{m.a * a + m.b * c, m.a * b + m.b * d,
                      m.c * a + m.d * c, m.c * b + m.d * d,
                      m.e * a + m.f * c + e, m.e * b + m.f * d + f};
    }
};

std::vector<std::string> filters_of(QPDFObjectHandle dict) {
    std::vector<std::string> names;
    auto filter = dict.getKey("/Filter");
    if (filter.isName()) {
        names.push_back(filter.getName());
    } else if (filter.isArray()) {
        for (auto &item : filter.getArrayAsVector()) {
            if (item.isName()) names.push_back(item.getName());
        }
    }
    return names;
}

int components_of(QPDFObjectHandle colorspace, bool &is_icc) {
    is_icc = false;
    if (colorspace.isName()) {
        auto name = colorspace.getName();
        if (name == "/DeviceGray") return 1;
        if (name == "/DeviceRGB") return 3;
        if (name == "/DeviceCMYK") return 4;
        return 0;
    }
    if (colorspace.isArray() && colorspace.getArrayNItems() == 2) {
        auto family = colorspace.getArrayItem(0);
        auto stream = colorspace.getArrayItem(1);
        if (family.isName() && family.getName() == "/ICCBased" && stream.isStream()) {
            auto n = stream.getDict().getKey("/N");
            if (n.isInteger()) {
                is_icc = true;
                return static_cast<int>(n.getIntValue());
            }
        }
    }
    return 0;
}
}

struct smz_pdf {
    QPDF qpdf;
    std::vector<Image> images;
    std::map<QPDFObjGen, size_t> index_of;
};

namespace {
class PlacementScanner : public QPDFObjectHandle::ParserCallbacks {
  public:
    PlacementScanner(smz_pdf *pdf, QPDFObjectHandle resources, Matrix start, std::set<QPDFObjGen> &visiting)
        : pdf_(pdf), resources_(resources), ctm_(start), visiting_(visiting) {}

    void handleObject(QPDFObjectHandle object) override {
        if (!object.isOperator()) {
            operands_.push_back(object);
            return;
        }
        auto op = object.getOperatorValue();
        if (op == "q") {
            stack_.push_back(ctm_);
        } else if (op == "Q") {
            if (!stack_.empty()) {
                ctm_ = stack_.back();
                stack_.pop_back();
            }
        } else if (op == "cm" && operands_.size() == 6) {
            double v[6];
            bool ok = true;
            for (int i = 0; i < 6; ++i) {
                if (!operands_[i].isNumber()) { ok = false; break; }
                v[i] = operands_[i].getNumericValue();
            }
            if (ok) ctm_ = ctm_.concat(Matrix{v[0], v[1], v[2], v[3], v[4], v[5]});
        } else if (op == "Do" && operands_.size() == 1 && operands_[0].isName()) {
            draw(operands_[0].getName());
        }
        operands_.clear();
    }

    void handleEOF() override {}

  private:
    void draw(const std::string &name) {
        if (!resources_.isDictionary()) return;
        auto xobjects = resources_.getKey("/XObject");
        if (!xobjects.isDictionary() || !xobjects.hasKey(name)) return;
        auto xobject = xobjects.getKey(name);
        if (!xobject.isStream()) return;
        auto dict = xobject.getDict();
        auto subtype = dict.getKey("/Subtype");
        if (!subtype.isName()) return;
        if (subtype.getName() == "/Image") {
            auto found = pdf_->index_of.find(xobject.getObjGen());
            if (found == pdf_->index_of.end()) return;
            auto &info = pdf_->images[found->second].info;
            double width_pt = std::hypot(ctm_.a, ctm_.b);
            double height_pt = std::hypot(ctm_.c, ctm_.d);
            if (width_pt <= 0 || height_pt <= 0) return;
            double dpi = std::max(info.width / (width_pt / 72.0), info.height / (height_pt / 72.0));
            info.effective_dpi = std::max(info.effective_dpi, dpi);
        } else if (subtype.getName() == "/Form") {
            auto key = xobject.getObjGen();
            if (visiting_.count(key)) return;
            visiting_.insert(key);
            Matrix form = ctm_;
            auto matrix = dict.getKey("/Matrix");
            if (matrix.isArray() && matrix.getArrayNItems() == 6) {
                double v[6];
                for (int i = 0; i < 6; ++i) {
                    auto item = matrix.getArrayItem(i);
                    v[i] = item.isNumber() ? item.getNumericValue() : (i == 0 || i == 3 ? 1 : 0);
                }
                form = ctm_.concat(Matrix{v[0], v[1], v[2], v[3], v[4], v[5]});
            }
            auto form_resources = dict.getKey("/Resources");
            PlacementScanner inner(pdf_, form_resources.isDictionary() ? form_resources : resources_, form, visiting_);
            try {
                xobject.parseAsContents(&inner);
            } catch (...) {
            }
            visiting_.erase(key);
        }
    }

    smz_pdf *pdf_;
    QPDFObjectHandle resources_;
    Matrix ctm_;
    std::vector<Matrix> stack_;
    std::vector<QPDFObjectHandle> operands_;
    std::set<QPDFObjGen> &visiting_;
};

void collect_images(smz_pdf *pdf) {
    for (auto &object : pdf->qpdf.getAllObjects()) {
        if (!object.isStream()) continue;
        auto dict = object.getDict();
        auto subtype = dict.getKey("/Subtype");
        if (!subtype.isName() || subtype.getName() != "/Image") continue;

        Image image;
        image.stream = object;
        auto &info = image.info;
        info.width = dict.getKey("/Width").isInteger() ? static_cast<int32_t>(dict.getKey("/Width").getIntValue()) : 0;
        info.height = dict.getKey("/Height").isInteger() ? static_cast<int32_t>(dict.getKey("/Height").getIntValue()) : 0;
        info.bits_per_component = dict.getKey("/BitsPerComponent").isInteger()
            ? static_cast<int32_t>(dict.getKey("/BitsPerComponent").getIntValue()) : 0;
        bool icc = false;
        info.components = components_of(dict.getKey("/ColorSpace"), icc);
        info.is_icc = icc ? 1 : 0;
        auto filters = filters_of(dict);
        info.is_jpeg = (filters.size() == 1 && filters[0] == "/DCTDecode") ? 1 : 0;
        info.encoded_length = dict.getKey("/Length").isInteger() ? dict.getKey("/Length").getIntValue() : 0;

        bool special = info.width <= 0 || info.height <= 0 || info.components == 0 || info.bits_per_component != 8
            || dict.getKey("/ImageMask").isBool() || dict.hasKey("/Decode") || dict.hasKey("/Mask");
        for (auto &filter : filters) {
            if (filter == "/CCITTFaxDecode" || filter == "/JBIG2Decode" || filter == "/JPXDecode") special = true;
        }
        auto smask = dict.getKey("/SMask");
        if (smask.isStream()) {
            image.smask = smask;
            auto mdict = smask.getDict();
            info.has_smask = 1;
            info.smask_width = mdict.getKey("/Width").isInteger() ? static_cast<int32_t>(mdict.getKey("/Width").getIntValue()) : 0;
            info.smask_height = mdict.getKey("/Height").isInteger() ? static_cast<int32_t>(mdict.getKey("/Height").getIntValue()) : 0;
            if (!mdict.getKey("/BitsPerComponent").isInteger() || mdict.getKey("/BitsPerComponent").getIntValue() != 8) special = true;
        }
        info.keep_untouched = special ? 1 : 0;
        pdf->index_of[object.getObjGen()] = pdf->images.size();
        pdf->images.push_back(image);
    }
    std::set<QPDFObjGen> masks;
    for (auto &image : pdf->images) {
        if (image.smask.isStream()) masks.insert(image.smask.getObjGen());
    }
    for (auto &image : pdf->images) {
        if (masks.count(image.stream.getObjGen())) image.info.keep_untouched = 1;
    }
}

int copy_out(std::shared_ptr<Buffer> buffer, uint8_t **data, size_t *length) {
    if (!buffer) return -1;
    *length = buffer->getSize();
    *data = static_cast<uint8_t *>(std::malloc(*length > 0 ? *length : 1));
    if (!*data) return -1;
    std::memcpy(*data, buffer->getBuffer(), *length);
    return 0;
}
}

extern "C" {
smz_pdf *smz_pdf_open(const char *path, const char *password, int *needs_password, char *error, size_t error_length) {
    if (needs_password) *needs_password = 0;
    auto pdf = std::make_unique<smz_pdf>();
    try {
        pdf->qpdf.setSuppressWarnings(true);
        pdf->qpdf.processFile(path, password);
        collect_images(pdf.get());
        return pdf.release();
    } catch (QPDFExc &exception) {
        if (exception.getErrorCode() == qpdf_e_password && needs_password) *needs_password = 1;
        copy_error(exception.what(), error, error_length);
    } catch (std::exception &exception) {
        copy_error(exception.what(), error, error_length);
    }
    return nullptr;
}

void smz_pdf_close(smz_pdf *pdf) { delete pdf; }

int smz_pdf_is_encrypted(smz_pdf *pdf) { return pdf && pdf->qpdf.isEncrypted() ? 1 : 0; }

int smz_pdf_page_count(smz_pdf *pdf) {
    if (!pdf) return 0;
    try {
        return static_cast<int>(QPDFPageDocumentHelper(pdf->qpdf).getAllPages().size());
    } catch (...) {
        return 0;
    }
}

int smz_pdf_is_signed(smz_pdf *pdf) {
    if (!pdf) return 0;
    try {
        auto root = pdf->qpdf.getRoot();
        auto form = root.getKey("/AcroForm");
        if (!form.isDictionary()) return 0;
        auto flags = form.getKey("/SigFlags");
        if (flags.isInteger() && (flags.getIntValue() & 1)) return 1;
        std::function<bool(QPDFObjectHandle)> visit = [&](QPDFObjectHandle field) -> bool {
            if (!field.isDictionary()) return false;
            auto type = field.getKey("/FT");
            if (type.isName() && type.getName() == "/Sig" && field.getKey("/V").isDictionary()) return true;
            auto kids = field.getKey("/Kids");
            if (kids.isArray()) {
                for (auto &kid : kids.getArrayAsVector()) {
                    if (visit(kid)) return true;
                }
            }
            return false;
        };
        auto fields = form.getKey("/Fields");
        if (fields.isArray()) {
            for (auto &field : fields.getArrayAsVector()) {
                if (visit(field)) return 1;
            }
        }
    } catch (...) {
    }
    return 0;
}

int smz_pdf_scan(smz_pdf *pdf, smz_pdf_page_callback callback, void *context) {
    if (!pdf) return 0;
    try {
        auto pages = QPDFPageDocumentHelper(pdf->qpdf).getAllPages();
        int count = static_cast<int>(pages.size());
        for (int i = 0; i < count; ++i) {
            auto &page = pages[static_cast<size_t>(i)];
            std::set<QPDFObjGen> visiting;
            PlacementScanner scanner(pdf, page.getAttribute("/Resources", false), Matrix{}, visiting);
            try {
                page.parseContents(&scanner);
            } catch (...) {
            }
            if (callback) callback(context, i + 1, count);
        }
    } catch (...) {
    }
    return static_cast<int>(pdf->images.size());
}

int smz_pdf_image_info_at(smz_pdf *pdf, int index, smz_pdf_image_info *info) {
    if (!pdf || index < 0 || static_cast<size_t>(index) >= pdf->images.size() || !info) return -1;
    *info = pdf->images[static_cast<size_t>(index)].info;
    return 0;
}

int smz_pdf_image_pixels(smz_pdf *pdf, int index, uint8_t **data, size_t *length) {
    if (!pdf || index < 0 || static_cast<size_t>(index) >= pdf->images.size()) return -1;
    try {
        return copy_out(pdf->images[static_cast<size_t>(index)].stream.getStreamData(qpdf_dl_all), data, length);
    } catch (...) {
        return -1;
    }
}

int smz_pdf_smask_pixels(smz_pdf *pdf, int index, uint8_t **data, size_t *length) {
    if (!pdf || index < 0 || static_cast<size_t>(index) >= pdf->images.size()) return -1;
    auto &image = pdf->images[static_cast<size_t>(index)];
    if (!image.smask.isStream()) return -1;
    try {
        return copy_out(image.smask.getStreamData(qpdf_dl_all), data, length);
    } catch (...) {
        return -1;
    }
}

int smz_pdf_replace_with_jpeg(smz_pdf *pdf, int index, const uint8_t *jpeg, size_t length, int width, int height, int components) {
    if (!pdf || index < 0 || static_cast<size_t>(index) >= pdf->images.size()) return -1;
    auto &image = pdf->images[static_cast<size_t>(index)];
    try {
        auto dict = image.stream.getDict();
        image.stream.replaceStreamData(std::string(reinterpret_cast<const char *>(jpeg), length),
                                       QPDFObjectHandle::newName("/DCTDecode"), QPDFObjectHandle::newNull());
        dict.replaceKey("/Width", QPDFObjectHandle::newInteger(width));
        dict.replaceKey("/Height", QPDFObjectHandle::newInteger(height));
        dict.replaceKey("/BitsPerComponent", QPDFObjectHandle::newInteger(8));
        dict.removeKey("/DecodeParms");
        if (!(image.info.is_icc && image.info.components == components)) {
            dict.replaceKey("/ColorSpace", QPDFObjectHandle::newName(components == 1 ? "/DeviceGray" : "/DeviceRGB"));
        }
        image.info.width = width;
        image.info.height = height;
        image.info.components = components;
        return 0;
    } catch (...) {
        return -1;
    }
}

int smz_pdf_replace_with_raw(smz_pdf *pdf, int index, const uint8_t *samples, size_t length, int width, int height) {
    if (!pdf || index < 0 || static_cast<size_t>(index) >= pdf->images.size()) return -1;
    auto &image = pdf->images[static_cast<size_t>(index)];
    try {
        auto dict = image.stream.getDict();
        image.stream.replaceStreamData(std::string(reinterpret_cast<const char *>(samples), length),
                                       QPDFObjectHandle::newNull(), QPDFObjectHandle::newNull());
        dict.replaceKey("/Width", QPDFObjectHandle::newInteger(width));
        dict.replaceKey("/Height", QPDFObjectHandle::newInteger(height));
        dict.replaceKey("/BitsPerComponent", QPDFObjectHandle::newInteger(8));
        dict.removeKey("/DecodeParms");
        image.info.width = width;
        image.info.height = height;
        return 0;
    } catch (...) {
        return -1;
    }
}

int smz_pdf_replace_smask(smz_pdf *pdf, int index, const uint8_t *samples, size_t length, int width, int height) {
    if (!pdf || index < 0 || static_cast<size_t>(index) >= pdf->images.size()) return -1;
    auto &image = pdf->images[static_cast<size_t>(index)];
    if (!image.smask.isStream()) return -1;
    try {
        auto dict = image.smask.getDict();
        image.smask.replaceStreamData(std::string(reinterpret_cast<const char *>(samples), length),
                                      QPDFObjectHandle::newNull(), QPDFObjectHandle::newNull());
        dict.replaceKey("/Width", QPDFObjectHandle::newInteger(width));
        dict.replaceKey("/Height", QPDFObjectHandle::newInteger(height));
        dict.replaceKey("/BitsPerComponent", QPDFObjectHandle::newInteger(8));
        dict.removeKey("/DecodeParms");
        image.info.smask_width = width;
        image.info.smask_height = height;
        return 0;
    } catch (...) {
        return -1;
    }
}

int smz_pdf_merge_duplicate_images(smz_pdf *pdf) {
    if (!pdf) return 0;
    std::map<std::string, QPDFObjectHandle> first_by_content;
    std::map<QPDFObjGen, QPDFObjectHandle> replacement;
    for (auto &image : pdf->images) {
        try {
            auto raw = image.stream.getRawStreamData();
            if (!raw) continue;
            std::string key = image.stream.getDict().unparse() + "|" +
                std::string(reinterpret_cast<const char *>(raw->getBuffer()), raw->getSize());
            auto found = first_by_content.find(key);
            if (found == first_by_content.end()) {
                first_by_content.emplace(std::move(key), image.stream);
            } else {
                replacement[image.stream.getObjGen()] = found->second;
            }
        } catch (...) {
        }
    }
    if (replacement.empty()) return 0;
    std::function<void(QPDFObjectHandle)> rewrite = [&](QPDFObjectHandle container) {
        if (container.isDictionary()) {
            for (auto &key : container.getKeys()) {
                auto value = container.getKey(key);
                if (value.isIndirect()) {
                    auto found = replacement.find(value.getObjGen());
                    if (found != replacement.end()) container.replaceKey(key, found->second);
                } else if (value.isDictionary() || value.isArray()) {
                    rewrite(value);
                }
            }
        } else if (container.isArray()) {
            for (int i = 0; i < container.getArrayNItems(); ++i) {
                auto value = container.getArrayItem(i);
                if (value.isIndirect()) {
                    auto found = replacement.find(value.getObjGen());
                    if (found != replacement.end()) container.setArrayItem(i, found->second);
                } else if (value.isDictionary() || value.isArray()) {
                    rewrite(value);
                }
            }
        }
    };
    for (auto &object : pdf->qpdf.getAllObjects()) {
        rewrite(object.isStream() ? object.getDict() : object);
    }
    return static_cast<int>(replacement.size());
}

int smz_pdf_write(smz_pdf *pdf, const char *path, char *error, size_t error_length) {
    if (!pdf) return -1;
    try {
        QPDFWriter writer(pdf->qpdf, path);
        writer.setObjectStreamMode(qpdf_o_generate);
        writer.setCompressStreams(true);
        writer.setRecompressFlate(true);
        writer.setPreserveEncryption(true);
        writer.write();
        return 0;
    } catch (std::exception &exception) {
        copy_error(exception.what(), error, error_length);
        return -1;
    }
}

void smz_pdf_free(void *pointer) { std::free(pointer); }
}
