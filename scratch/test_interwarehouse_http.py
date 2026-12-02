import http.cookiejar
import os
import re
import sys
import urllib.parse
import urllib.request


BASE_URL = os.environ.get("SDMS_TEST_URL", "http://127.0.0.1:5198")
PASSWORD = os.environ["SDMS_TEST_PASSWORD"]


def session():
    cookies = http.cookiejar.CookieJar()
    return urllib.request.build_opener(urllib.request.HTTPCookieProcessor(cookies))


def get(opener, path):
    response = opener.open(BASE_URL + path)
    return response.geturl(), response.status, response.read().decode("utf-8")


def token(html):
    match = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', html)
    if not match:
        match = re.search(r'value="([^"]+)"[^>]*name="__RequestVerificationToken"', html)
    if not match:
        raise AssertionError("Không tìm thấy antiforgery token")
    return match.group(1)


def post(opener, path, values):
    request = urllib.request.Request(
        BASE_URL + path,
        data=urllib.parse.urlencode(values).encode("utf-8"),
        method="POST",
        headers={"Content-Type": "application/x-www-form-urlencoded"},
    )
    response = opener.open(request)
    return response.geturl(), response.status, response.read().decode("utf-8")


def login(identifier):
    opener = session()
    _, _, html = get(opener, "/Identity/Account/Login")
    final_url, _, html = post(
        opener,
        "/Identity/Account/Login",
        {
            "Input.Identifier": identifier,
            "Input.Password": PASSWORD,
            "Input.RememberMe": "false",
            "__RequestVerificationToken": token(html),
        },
    )
    if "/Identity/Account/Login" in final_url:
        raise AssertionError(f"Đăng nhập thất bại: {identifier}")
    return opener


def require_page(opener, path, expected):
    final_url, status, html = get(opener, path)
    assert status == 200, (path, status)
    assert "AccessDenied" not in final_url, (path, final_url)
    for value in expected:
        assert value in html, (path, value)


def require_denied(opener, path):
    final_url, _, _ = get(opener, path)
    assert "AccessDenied" in final_url, (path, final_url)


def create_staff(admin, phone, email, role):
    _, _, html = get(admin, "/Admin/Staff")
    post(
        admin,
        "/Admin/CreateStaff",
        {
            "hoTen": f"Test {role}",
            "soDienThoai": phone,
            "email": email,
            "chucVu": role,
            "password": PASSWORD,
            "__RequestVerificationToken": token(html),
        },
    )


def main():
    anonymous = session()
    final_url, _, _ = get(anonymous, "/Admin/WarehouseTransfers")
    assert "/Identity/Account/Login" in final_url

    admin = login("testadmin@sdms.local")
    require_page(admin, "/Admin/WarehouseTransfers", ["CreateWarehouseTransfer", "Sai lệch"])
    require_page(admin, "/Warehouse/Transfers", ["ConfirmTransferExport", "ConfirmTransferReceipt"])
    require_denied(admin, "/InterWarehouse/Index")

    create_staff(admin, "0900000011", "warehouse-test@sdms.local", "WarehouseShipper")
    create_staff(admin, "0900000012", "interwarehouse-test@sdms.local", "InterWarehouseShipper")

    warehouse = login("0900000011")
    require_page(warehouse, "/Warehouse/Transfers", ["ConfirmTransferExport", "ConfirmTransferReceipt"])
    require_denied(warehouse, "/InterWarehouse/Index")

    interwarehouse = login("0900000012")
    require_page(interwarehouse, "/InterWarehouse/Index", ["AcceptTransfer", "ConfirmHandover", "soKienThucNhan"])
    require_denied(interwarehouse, "/Warehouse/Transfers")

    print("PASS: login, native views, antiforgery, role isolation, transfer forms")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(f"FAIL: {error}", file=sys.stderr)
        raise
