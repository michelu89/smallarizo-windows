#include "smz_native.h"

#include <qpdf/QPDF.hh>
#include <qpdf/QPDFExc.hh>
#include <qpdf/QPDFObjectHandle.hh>
#include <qpdf/QPDFPageDocumentHelper.hh>
#include <qpdf/QPDFPageObjectHelper.hh>
#include <qpdf/QPDFWriter.hh>

#include <cstdio>
#include <cstring>
#include <functional>
#include <memory>
#include <string>
#include <vector>

struct smz_pdf_merge {
    QPDF output;
    std::vector<std::unique_ptr<QPDF>> sources;
    int images = 0;
};

namespace {
constexpr double page_width = 595.28;

void copy_message(const std::string &message, char *error, size_t length) {
    if (error && length > 0) {
        std::strncpy(error, message.c_str(), length - 1);
        error[length - 1] = '\0';
    }
}

bool is_signature_field(QPDFObjectHandle field) {
    for (int depth = 0; depth < 32 && field.isDictionary(); ++depth) {
        auto type = field.getKey("/FT");
        if (type.isName()) return type.getName() == "/Sig";
        field = field.getKey("/Parent");
    }
    return false;
}

bool has_signature(QPDF &pdf) {
    auto form = pdf.getRoot().getKey("/AcroForm");
    if (!form.isDictionary()) return false;
    auto flags = form.getKey("/SigFlags");
    if (flags.isInteger() && (flags.getIntValue() & 1)) return true;
    std::function<bool(QPDFObjectHandle, int)> visit = [&](QPDFObjectHandle field, int depth) -> bool {
        if (!field.isDictionary() || depth > 32) return false;
        auto type = field.getKey("/FT");
        if (type.isName() && type.getName() == "/Sig" && field.getKey("/V").isDictionary()) return true;
        auto kids = field.getKey("/Kids");
        if (kids.isArray()) {
            for (auto &kid : kids.getArrayAsVector()) {
                if (visit(kid, depth + 1)) return true;
            }
        }
        return false;
    };
    auto fields = form.getKey("/Fields");
    if (fields.isArray()) {
        for (auto &field : fields.getArrayAsVector()) {
            if (visit(field, 0)) return true;
        }
    }
    return false;
}

void strip_signature_widgets(QPDFObjectHandle page) {
    auto annots = page.getKey("/Annots");
    if (!annots.isArray()) return;
    auto kept = QPDFObjectHandle::newArray();
    for (auto &annot : annots.getArrayAsVector()) {
        auto subtype = annot.isDictionary() ? annot.getKey("/Subtype") : QPDFObjectHandle::newNull();
        bool widget = subtype.isName() && subtype.getName() == "/Widget";
        if (widget && is_signature_field(annot)) continue;
        kept.appendItem(annot);
    }
    page.replaceKey("/Annots", kept);
}
}

extern "C" {
smz_pdf_merge *smz_pdf_merge_new(void) {
    try {
        auto merge = std::make_unique<smz_pdf_merge>();
        merge->output.setSuppressWarnings(true);
        merge->output.emptyPDF();
        return merge.release();
    } catch (...) {
        return nullptr;
    }
}

int smz_pdf_merge_add_pdf(smz_pdf_merge *merge, const char *path, const char *password, int *needs_password, int *flags,
                          char *error, size_t error_length) {
    if (needs_password) *needs_password = 0;
    if (flags) *flags = 0;
    if (!merge || !path) return -1;
    try {
        auto source = std::make_unique<QPDF>();
        source->setSuppressWarnings(true);
        source->processFile(path, password);
        int noted = 0;
        if (source->isEncrypted()) noted |= SMZ_MERGE_ENCRYPTED;
        bool signed_pdf = has_signature(*source);
        if (signed_pdf) noted |= SMZ_MERGE_SIGNED;
        auto outlines = source->getRoot().getKey("/Outlines");
        if (outlines.isDictionary() && outlines.getKey("/First").isDictionary()) noted |= SMZ_MERGE_OUTLINE;
        source->pushInheritedAttributesToPage();
        QPDFPageDocumentHelper target(merge->output);
        int added = 0;
        for (auto &page : QPDFPageDocumentHelper(*source).getAllPages()) {
            auto object = page.getObjectHandle();
            if (signed_pdf) strip_signature_widgets(object);
            target.addPage(page, false);
            ++added;
        }
        merge->sources.push_back(std::move(source));
        if (flags) *flags = noted;
        return added;
    } catch (QPDFExc &exception) {
        if (exception.getErrorCode() == qpdf_e_password && needs_password) *needs_password = 1;
        copy_message(exception.what(), error, error_length);
    } catch (std::exception &exception) {
        copy_message(exception.what(), error, error_length);
    }
    return -1;
}

int smz_pdf_merge_add_jpeg(smz_pdf_merge *merge, const uint8_t *jpeg, size_t length, int width, int height, int components) {
    if (!merge || !jpeg || length == 0 || width <= 0 || height <= 0) return -1;
    try {
        auto &pdf = merge->output;
        auto image = QPDFObjectHandle::newStream(&pdf);
        auto dict = image.getDict();
        dict.replaceKey("/Type", QPDFObjectHandle::newName("/XObject"));
        dict.replaceKey("/Subtype", QPDFObjectHandle::newName("/Image"));
        dict.replaceKey("/Width", QPDFObjectHandle::newInteger(width));
        dict.replaceKey("/Height", QPDFObjectHandle::newInteger(height));
        dict.replaceKey("/BitsPerComponent", QPDFObjectHandle::newInteger(8));
        dict.replaceKey("/ColorSpace", QPDFObjectHandle::newName(components == 1 ? "/DeviceGray" : "/DeviceRGB"));
        image.replaceStreamData(std::string(reinterpret_cast<const char *>(jpeg), length), QPDFObjectHandle::newName("/DCTDecode"),
                                QPDFObjectHandle::newNull());

        double page_height = page_width * static_cast<double>(height) / static_cast<double>(width);
        char content[160];
        std::snprintf(content, sizeof(content), "q %.4f 0 0 %.4f 0 0 cm /Im0 Do Q", page_width, page_height);
        auto contents = QPDFObjectHandle::newStream(&pdf, std::string(content));

        auto xobjects = QPDFObjectHandle::newDictionary();
        xobjects.replaceKey("/Im0", image);
        auto resources = QPDFObjectHandle::newDictionary();
        resources.replaceKey("/XObject", xobjects);
        auto box = QPDFObjectHandle::newArray();
        box.appendItem(QPDFObjectHandle::newInteger(0));
        box.appendItem(QPDFObjectHandle::newInteger(0));
        box.appendItem(QPDFObjectHandle::newReal(page_width, 2));
        box.appendItem(QPDFObjectHandle::newReal(page_height, 2));

        auto page = QPDFObjectHandle::newDictionary();
        page.replaceKey("/Type", QPDFObjectHandle::newName("/Page"));
        page.replaceKey("/MediaBox", box);
        page.replaceKey("/Resources", resources);
        page.replaceKey("/Contents", contents);
        QPDFPageDocumentHelper(pdf).addPage(QPDFPageObjectHelper(pdf.makeIndirectObject(page)), false);
        ++merge->images;
        return 1;
    } catch (...) {
        return -1;
    }
}

int smz_pdf_merge_page_count(smz_pdf_merge *merge) {
    if (!merge) return 0;
    try {
        return static_cast<int>(QPDFPageDocumentHelper(merge->output).getAllPages().size());
    } catch (...) {
        return 0;
    }
}

int smz_pdf_merge_write(smz_pdf_merge *merge, const char *path, char *error, size_t error_length) {
    if (!merge || !path) return -1;
    try {
        QPDFWriter writer(merge->output, path);
        writer.setObjectStreamMode(qpdf_o_generate);
        writer.setCompressStreams(true);
        writer.write();
        return 0;
    } catch (std::exception &exception) {
        copy_message(exception.what(), error, error_length);
        return -1;
    }
}

void smz_pdf_merge_free(smz_pdf_merge *merge) { delete merge; }
}
