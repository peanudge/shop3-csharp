;;; 8장. 숫자와 계산 — "배터리처럼 줄어드는 값은? '모두 ~한가'는 어떻게 묻나?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/08-numbers.lisp
;;;
;;; 사실에 숫자를 넣을 수 있다: (battery r1 5).
;;; precondition 안에서
;;;   (call 함수 인자...)        Lisp 함수를 불러 참/거짓을 본다.  예: (call >= ?n 1)
;;;   (assign ?변수 식)          식의 값을 변수에 묶는다.         예: (assign ?n2 (call - ?n 1))
;;;   (forall (?x ...) 조건 결과) 조건을 만족하는 모든 경우에 결과가 참인가
;;; 값을 "바꾸는" 문법은 따로 없다: 옛 사실을 지우고 새 사실을 더한다.
;;;
;;; 4장에 배터리를 더했다. 한 칸 움직일 때마다 1이 줄고, dock에서 !charge하면 5가 된다.
;;; fetch는 배터리가 4 이상일 때만 바로 가고, 모자라면 충전하러 갔다가 다시 fetch한다.
;;; fetch-all의 done 갈래는 forall로 "모든 상자가 목적지에 있다"를 확인하고 보고를 남긴다.

(in-package :shop-user)

(defdomain warehouse-08
  (
   (:operator (!move ?r ?from ?to)
              ((at ?r ?from) (connected ?from ?to)
               (battery ?r ?n) (call >= ?n 1)          ; 1 이상 남아야 움직인다
               (assign ?n2 (call - ?n 1)))             ; 새 값 계산
              ((at ?r ?from) (battery ?r ?n))          ; 옛 값 지우고
              ((at ?r ?to) (battery ?r ?n2)))          ; 새 값 더하기

   (:operator (!charge ?r)
              ((at ?r dock) (battery ?r ?n))
              ((battery ?r ?n))
              ((battery ?r 5)))

   (:operator (!pick-up ?r ?b ?room)
              ((at ?r ?room) (at ?b ?room) (hand-empty ?r))
              ((at ?b ?room) (hand-empty ?r))
              ((holding ?r ?b)))

   (:operator (!drop ?r ?b ?room)
              ((at ?r ?room) (holding ?r ?b))
              ((holding ?r ?b))
              ((at ?b ?room) (hand-empty ?r)))

   (:operator (!report ?_msg)
              ()
              ()
              ())

   (:method (go-to ?r ?to)
            already-there
            ((at ?r ?to))
            ()
            one-step
            ((at ?r ?from) (connected ?from ?to))
            ((!move ?r ?from ?to))
            via-aisle
            ((at ?r ?from) (connected ?from aisle) (connected aisle ?to))
            ((!move ?r ?from aisle) (!move ?r aisle ?to)))

   (:method (fetch ?b ?to)
            enough-battery
            ((robot ?r) (at ?b ?from) (battery ?r ?n) (call >= ?n 4))
            ((go-to ?r ?from)
             (!pick-up ?r ?b ?from)
             (go-to ?r ?to)
             (!drop ?r ?b ?to))
            recharge-first
            ((robot ?r))
            ((go-to ?r dock) (!charge ?r) (fetch ?b ?to)))

   (:method (fetch-all)
            done
            ((forall (?b ?to) ((destination ?b ?to)) ((at ?b ?to))))
            ((!report all-delivered))
            next
            ((destination ?b ?to) (not (at ?b ?to)))
            ((fetch ?b ?to) (fetch-all)))))

(defproblem ch08 warehouse-08
  ((robot r1) (at r1 dock) (hand-empty r1) (battery r1 5)
   (at box1 shelf-a) (destination box1 packing)
   (at box2 shelf-b) (destination box2 packing)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle)
   (connected aisle packing) (connected packing aisle)
   (connected shelf-a packing) (connected packing shelf-a))
  ((fetch-all)))
